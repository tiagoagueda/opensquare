using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Geology
{
    /// <summary>
    /// How far and how deep an extraction site reaches (issue #134,
    /// docs/GEOLOGY.md "Extraction sites"), by the industry's <c>resource</c>
    /// (core.economy's goods.lua). An open pit (aggregates, clay) works the
    /// ground of its permit down to its floor (<see cref="PitWorks"/>); a mine's galleries and a
    /// field's wells reach out from the site, the wells to any depth.
    /// </summary>
    public static class ExtractionReach
    {
        /// <summary>Radius of the premises themselves: a disc of their floor area, at least half a 32 m cell.</summary>
        public static float SiteRadius(int floorAreaM2) => Math.Max(16f, (float)Math.Sqrt(Math.Max(0, floorAreaM2) / Math.PI));

        /// <summary>How far beyond the premises the workings reach, metres.</summary>
        public static float ExtraRadius(string resource) => resource switch
        {
            "metal_ore" or "coal" or "salt" => 400f,
            "oil_gas" => 1_000f,
            "geothermal" => 1_000f,
            _ => 0f,
        };

        /// <summary>How deep below the original ground the workings go, metres; infinity for wells.</summary>
        public static float Depth(string resource) => resource switch
        {
            "aggregates" => 80f,
            "clay" => 20f,
            "metal_ore" => 1_000f,
            "coal" or "salt" => 800f,
            _ => float.PositiveInfinity,
        };

        public static float Radius(string resource, int floorAreaM2) => SiteRadius(floorAreaM2) + ExtraRadius(resource);

        /// <summary>
        /// The deposit kinds an output good of an industry's resource comes
        /// from: an oil and gas field's crude oil from oil, its natural gas from
        /// gas; otherwise every kind of the resource (<see cref="ResourceDeposits.ForIndustryResource"/>).
        /// </summary>
        public static ResourceKind[] KindsFor(string resource, string good)
        {
            if (resource == "oil_gas")
            {
                if (good == "crude_oil") return new[] { ResourceKind.Oil };
                if (good == "natural_gas") return new[] { ResourceKind.NaturalGas };
            }

            return ResourceDeposits.ForIndustryResource(resource);
        }
    }

    /// <summary>
    /// The economy's view of the map's deposits (<see cref="INaturalResources"/>,
    /// issue #134): an extraction site reaches the 32 m cells within
    /// <see cref="ExtractionReach.Radius"/> of its premises, down to
    /// <see cref="ExtractionReach.Depth"/> below the original ground at its
    /// centre (the deposits are placed from the original ground). Quarries and
    /// clay pits, given the map's ground, dig theirs instead
    /// (<see cref="PitWorks"/>, issue #1811). A site opens only where surveys
    /// show <see cref="YearsToOpen"/> years of its first workers' output within
    /// reach and above the floor (issues #133, #1811), and, given the map's <see cref="ExtractionPermits"/>,
    /// only inside an environmental permit for its resource (issue #136). It
    /// takes what the deposits truly hold, eating them
    /// through <see cref="ResourceDeposits"/>' saved extraction layers, shared
    /// over the cells by what each has, in a fixed order. Resources that are
    /// not underground (fish, forest) never run out here, and no site reaches them.
    /// Main thread only, like the geology.
    /// </summary>
    public sealed class ExtractionSites : INaturalResources
    {
        /// <summary>What surveys must show within reach for a site to open when its output is not known, tonnes (MWh for geothermal).</summary>
        public const float MinimumKnownTonnes = 1_000f;

        /// <summary>Years of its first workers' output surveys must show for a site to open.</summary>
        public const double YearsToOpen = 5.0;

        readonly Func<ResourceDeposits> m_Deposits;

        // The ground open pits lower (issue #135); null, or returning null, leaves the ground alone.
        readonly Func<IPitGround> m_Ground;

        // The environmental permits a site needs to open (issue #136); null, or returning null, asks for none.
        readonly Func<ExtractionPermits> m_Permits;

        // The working pits and the town round them (issue #1811), and what a resource's industry takes out in a year.
        readonly Func<PitBook> m_Book;
        readonly IPitSurroundings m_Around;
        readonly Func<string, SiteOutput> m_Output;
        PitWorks m_Works;

        // The cells and what each holds above the floor, from the last RemainingTonnes, for the Extract that follows it.
        ResourceDeposits m_CacheDeposits;
        string m_CacheResource, m_CacheGood;
        MapPoint m_CacheAt;
        int m_CacheArea;
        List<(ResourceKind kind, int i, int j, float available)> m_Cache;

        /// <param name="deposits">The map's deposits now; null with no map or geology.</param>
        /// <param name="ground">The map's ground, which quarries and clay pits dig (<see cref="OpenPits"/>); null to leave it alone.</param>
        /// <param name="permits">The map's environmental permits (<see cref="ExtractionPermits"/>): a site opens only inside one for its resource; null to ask for none.</param>
        /// <param name="book">The map's working pits; needed with a ground.</param>
        /// <param name="around">What stands round a pit and whose land it is; null keeps pits to a square of their floor area.</param>
        /// <param name="output">What an industry's resource yields a year (<see cref="SiteOutput.Of"/>); null: <see cref="MinimumKnownTonnes"/> are enough to open.</param>
        public ExtractionSites(Func<ResourceDeposits> deposits, Func<IPitGround> ground = null, Func<ExtractionPermits> permits = null,
            Func<PitBook> book = null, IPitSurroundings around = null, Func<string, SiteOutput> output = null)
        {
            m_Deposits = deposits ?? throw new ArgumentNullException(nameof(deposits));
            m_Ground = ground;
            m_Permits = permits;
            m_Book = book;
            m_Around = around;
            m_Output = output;
        }

        public ExtractionSites(ResourceDeposits deposits, IPitGround ground = null, ExtractionPermits permits = null,
            PitBook book = null, IPitSurroundings around = null, Func<string, SiteOutput> output = null)
            : this(() => deposits, ground == null ? null : () => ground, permits == null ? null : () => permits,
                book == null ? null : () => book, around, output)
        {
        }

        SiteOutput OutputOf(string resource) => m_Output?.Invoke(resource) ?? default;

        /// <summary>The digger of an open pit's resource, or null where the ground is left alone.</summary>
        PitWorks Works(ResourceDeposits d, string resource)
        {
            if (!OpenPits.IsOpenPit(resource)) return null;
            IPitGround ground = m_Ground?.Invoke();
            PitBook book = m_Book?.Invoke();
            if (ground == null || book == null) return null;
            ExtractionPermits permits = m_Permits?.Invoke();
            if (m_Works == null || !m_Works.Fits(d, ground, permits, book)) m_Works = new PitWorks(d, ground, permits, book, m_Around);
            return m_Works;
        }

        /// <summary>The floor of a site's workings: the original ground at its centre less the resource's depth.</summary>
        public static float FloorY(ResourceDeposits deposits, string resource, MapPoint at)
        {
            float depth = ExtractionReach.Depth(resource);
            if (float.IsPositiveInfinity(depth)) return float.NegativeInfinity;
            return SurfaceY(deposits, at) - depth;
        }

        /// <summary>The original ground at a place, metres.</summary>
        public static float SurfaceY(ResourceDeposits deposits, MapPoint at) => deposits.Model.ColumnAt(at.X, at.Z).OriginalSurfaceY;

        public bool Reaches(string resource, MapPoint at, int floorAreaM2)
        {
            ResourceDeposits d = m_Deposits();
            ResourceKind[] kinds = ResourceDeposits.ForIndustryResource(resource);
            if (d == null || kinds.Length == 0) return false;
            ExtractionPermits permits = m_Permits?.Invoke();
            if (permits != null && !permits.Covers(resource, at)) return false;
            SiteOutput output = OutputOf(resource);
            double enough = output.StartYearTonnes > 0 ? output.StartYearTonnes * YearsToOpen : MinimumKnownTonnes;
            PitWorks works = Works(d, resource);
            if (works != null) return works.Shows(resource, at, floorAreaM2, enough);
            float floor = FloorY(d, resource, at);
            List<(int i, int j)> cells = d.CellsAround(at.X, at.Z, ExtractionReach.Radius(resource, floorAreaM2));
            double known = 0;
            foreach (ResourceKind kind in kinds)
            {
                foreach ((int i, int j) in cells)
                {
                    known += KnownAbove(d, kind, i, j, floor);
                    if (known >= enough) return true;
                }
            }

            return false;
        }

        /// <summary>What surveys say is left of a cell above a floor: their estimate shared over its depth as the deposits lie, less what was taken.</summary>
        static double KnownAbove(ResourceDeposits d, ResourceKind kind, int i, int j, float floorY)
        {
            double known = d.KnownOriginal(kind, i, j);
            if (known <= 0) return 0;
            if (!float.IsNegativeInfinity(floorY))
            {
                double all = d.Original(kind, i, j);
                if (all <= 0) return 0;
                known *= d.OriginalBetween(kind, i, j, float.PositiveInfinity, floorY) / all;
            }

            return Math.Max(0.0, known - d.ExtractedAt(kind, i, j));
        }

        public double RemainingTonnes(string resource, string good, MapPoint at, int floorAreaM2)
        {
            ResourceDeposits d = m_Deposits();
            ResourceKind[] kinds = ExtractionReach.KindsFor(resource, good);
            if (d == null || kinds.Length == 0)
            {
                m_Cache = null;
                return double.PositiveInfinity;
            }

            SiteOutput output = OutputOf(resource);
            PitWorks works = Works(d, resource);
            if (works != null) return works.Remaining(resource, at, floorAreaM2, output);

            List<(ResourceKind, int, int, float)> cells = Available(d, kinds, resource, at, floorAreaM2);
            m_CacheDeposits = d;
            m_CacheResource = resource;
            m_CacheGood = good;
            m_CacheAt = at;
            m_CacheArea = floorAreaM2;
            m_Cache = cells;
            double sum = 0;
            foreach ((_, _, _, float available) in cells) sum += available;

            // The workings have now seen for themselves what the surveys guessed (issue #1811).
            if (sum < output.StartYearTonnes)
            {
                foreach ((int i, int j) in d.CellsAround(at.X, at.Z, ExtractionReach.Radius(resource, floorAreaM2)))
                {
                    foreach (ResourceKind kind in kinds) d.RecordSurvey(kind, i, j, 0);
                }
            }

            return sum;
        }

        public double Extract(string resource, string good, MapPoint at, int floorAreaM2, double tonnes)
        {
            List<(ResourceKind kind, int i, int j, float available)> cells = m_Cache;
            m_Cache = null;
            if (!(tonnes > 0)) return 0;
            ResourceDeposits d = m_Deposits();
            ResourceKind[] kinds = ExtractionReach.KindsFor(resource, good);
            if (d == null || kinds.Length == 0) return tonnes;
            PitWorks works = Works(d, resource);
            if (works != null) return works.Haulage(resource, at, floorAreaM2, tonnes, OutputOf(resource));
            if (cells == null || d != m_CacheDeposits || resource != m_CacheResource || good != m_CacheGood || !at.Equals(m_CacheAt) || floorAreaM2 != m_CacheArea)
            {
                cells = Available(d, kinds, resource, at, floorAreaM2);
            }

            double total = 0;
            foreach ((_, _, _, float available) in cells) total += available;
            if (total <= 0) return 0;
            double share = Math.Min(1.0, tonnes / total);
            double taken = 0;
            var touched = new List<NumberLayer>(kinds.Length);
            foreach ((ResourceKind kind, int i, int j, float available) in cells)
            {
                float take = (float)(available * share);
                if (take <= 0f) continue;
                NumberLayer layer = d.Extracted(kind);
                layer.Add(i, j, take);
                if (!touched.Contains(layer)) touched.Add(layer);
                taken += take;
            }

            foreach (NumberLayer layer in touched) layer.Flush();
            return taken;
        }

        /// <summary>The cells in reach holding some of the kinds above the floor, kind by kind, then by Z then X.</summary>
        static List<(ResourceKind, int, int, float)> Available(ResourceDeposits d, ResourceKind[] kinds, string resource, MapPoint at, int floorAreaM2)
        {
            float floor = FloorY(d, resource, at);
            List<(int i, int j)> cells = d.CellsAround(at.X, at.Z, ExtractionReach.Radius(resource, floorAreaM2));
            var list = new List<(ResourceKind, int, int, float)>();
            foreach (ResourceKind kind in kinds)
            {
                foreach ((int i, int j) in cells)
                {
                    float available = d.RemainingBetween(kind, i, j, float.PositiveInfinity, floor);
                    if (available > 0f) list.Add((kind, i, j, available));
                }
            }

            return list;
        }
    }
}
