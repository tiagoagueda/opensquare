using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>The firm at a siding's building as the economy knows it now.</summary>
    public struct LotFirm
    {
        /// <summary>The premises there (<see cref="Firm.SiteId"/>); -1 when the building has none.</summary>
        public int Site;

        /// <summary>No firm with goods is there: none at all, or one that neither sends nor receives any.</summary>
        public bool Gone;

        public static readonly LotFirm None = new LotFirm { Site = -1, Gone = true };
    }

    /// <summary>
    /// Whose siding a loading place is (#1363): one that lies at least half on one firm's lot is that firm's, whichever firm
    /// is in the building. The simulation finds the buildings; the measures and the rules are here.
    /// </summary>
    public static class FirmLots
    {
        /// <summary>The share of a place that must lie on a lot for it to be its firm's siding.</summary>
        public const double LeastShare = 0.5;

        /// <summary>The least floor area of shops, works and farms that makes a building one for firms with goods, m², as for premises at all.</summary>
        public const float LeastFloorArea = 20f;

        /// <summary>The ground two rectangles share, m².</summary>
        public static double Shared(in Rect2 a, in Rect2 b)
        {
            // The first cut to the second's four edges, one after the other; each cut adds one corner at most, and rounding on
            // an edge a few more.
            var from = new float2[64];
            var to = new float2[64];
            a.Corners(from);
            int n = 4;
            for (int side = 0; side < 4 && n > 0; side++)
            {
                float2 axis = side < 2 ? b.Right : b.Forward;
                float half = side < 2 ? b.HalfSize.x : b.HalfSize.y, sign = side % 2 == 0 ? 1f : -1f;
                int kept = 0;
                for (int i = 0; i < n; i++)
                {
                    float2 p = from[i], q = from[(i + 1) % n];
                    float dp = half - sign * math.dot(p - b.Centre, axis), dq = half - sign * math.dot(q - b.Centre, axis);
                    if (dp >= 0f) to[kept++] = p;
                    if ((dp > 0f && dq < 0f) || (dp < 0f && dq > 0f)) to[kept++] = p + (q - p) * (dp / (dp - dq));
                }

                (from, to) = (to, from);
                n = kept;
            }

            // Measured from the first corner, so that ground far from the middle of the map loses nothing.
            double twice = 0;
            for (int i = 1; i + 1 < n; i++)
            {
                float2 p = from[i] - from[0], q = from[i + 1] - from[0];
                twice += (double)p.x * q.y - (double)p.y * q.x;
            }

            return Math.Abs(twice) / 2.0;
        }

        /// <summary>The share of a place's ground, given in pieces, that lies on a lot, 0 to 1.</summary>
        public static double Share(IReadOnlyList<Rect2> ground, in Rect2 lot)
        {
            double all = 0, on = 0;
            foreach (Rect2 r in ground)
            {
                all += r.Area;
                on += Shared(r, lot);
            }

            return all > 0 ? on / all : 0;
        }

        /// <summary>Whether a share is enough; a drag that ends right on the half counts.</summary>
        public static bool Enough(double share) => share >= LeastShare - 1e-3;

        /// <summary>Whether a building is one for firms with goods, whoever is in it: a factory, a mine, a farm, a warehouse or shops, not one that is mostly homes, and not offices.</summary>
        public static bool ForGoods(float housingArea, float shopsArea, float officesArea, float industryArea, float farmingArea) =>
            shopsArea + industryArea + farmingArea >= LeastFloorArea && !MostlyHomes(housingArea, shopsArea, officesArea, industryArea, farmingArea);

        /// <summary>
        /// Whether firms can ever move into a building: it has premises, or lost them to a fire or to neglect and gets them back
        /// (<paramref name="zone"/>). A real place's buildings outside any zone have none, now or later.
        /// </summary>
        public static bool TakesFirms(bool premises, byte zone) => premises || zone != 0;

        /// <summary>Whether homes are the main use of a building, as <see cref="Building.MainUse"/> counts.</summary>
        public static bool MostlyHomes(float housingArea, float shopsArea, float officesArea, float industryArea, float farmingArea) =>
            housingArea >= Math.Max(Math.Max(shopsArea, officesArea), Math.Max(industryArea, farmingArea));

        /// <summary>Whether firms of an industry send or receive anything a train could bring, and not only services.</summary>
        public static bool HasGoods(IndustryDef industry, IReadOnlyList<GoodDef> goods)
        {
            if (industry == null || goods == null) return false;
            bool Real(int good) => good >= 0 && good < goods.Count && !goods[good].IsService;
            foreach (GoodRate r in industry.Inputs)
            {
                if (Real(r.Good)) return true;
            }

            foreach (GoodRate r in industry.Outputs)
            {
                if (Real(r.Good)) return true;
            }

            foreach (int good in industry.Sells)
            {
                if (Real(good)) return true;
            }

            return false;
        }

        /// <summary>The premises of a building with the firm in them, or null for none: whether a siding there is open.</summary>
        public static LotFirm FirmAt(int site, Firm firm, IReadOnlyList<GoodDef> goods) => new LotFirm
        {
            Site = site, Gone = firm == null || firm.State != FirmState.Active || !HasGoods(firm.Industry, goods),
        };

        /// <summary>
        /// A mark of whose the sidings are: it changes when a firm moves in or leaves, when a building's premises get another
        /// id and when another building takes a siding over, and with nothing else. 0 without sidings.
        /// </summary>
        /// <param name="sidings">Each siding's terminal and building, by persistent id, in the terminals' order.</param>
        public static ulong Mark(IReadOnlyList<(long terminal, long building, LotFirm firm)> sidings)
        {
            if (sidings.Count == 0) return 0;
            ulong mark = 14695981039346656037UL;
            void Add(long value) => mark = unchecked((mark ^ (ulong)value) * 1099511628211UL);
            foreach ((long terminal, long building, LotFirm firm) in sidings)
            {
                Add(terminal);
                Add(building);
                Add(firm.Site);
                Add(firm.Gone ? 1 : 2);
            }

            return mark;
        }

        /// <summary>What a firm sends and receives that its siding takes, and what it does not, as names in the catalogue's order, English.</summary>
        public static void GoodsOf(TerminalModel siding, IndustryDef industry, IReadOnlyList<GoodDef> goods, List<string> taken, List<string> not)
        {
            taken.Clear();
            not.Clear();
            if (siding == null || industry == null || goods == null) return;
            var its = new SortedDictionary<int, bool>();
            void Add(int good, FreightDirection direction)
            {
                if (good < 0 || good >= goods.Count || goods[good].IsService) return;
                its.TryGetValue(good, out bool already);
                its[good] = already || siding.Takes(goods[good], direction);
            }

            foreach (GoodRate r in industry.Inputs) Add(r.Good, FreightDirection.Import);
            foreach (int good in industry.Sells) Add(good, FreightDirection.Import);
            foreach (GoodRate r in industry.Outputs) Add(r.Good, FreightDirection.Export);
            foreach (KeyValuePair<int, bool> g in its) (g.Value ? taken : not).Add(goods[g.Key].Name ?? goods[g.Key].Id);
        }

        // TRANSLATORS: why a loading place cannot be drawn on this land: the firm there makes, uses and sells only services (an office, a hairdresser), so a railway siding would be of no use to it.
        public static readonly string NoGoods = Translations.Mark("The firm on this land sends and receives no goods");
        // TRANSLATORS: why a firm's railway siding cannot be made this size: too much of it would lie outside the firm's land.
        public static readonly string OffLot = Translations.Mark("At least half of a firm's siding must lie on its land");
    }
}
