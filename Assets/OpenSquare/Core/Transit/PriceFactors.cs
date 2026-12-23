using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The families of cost a regional factor applies to (second audit X7): civil works and equipment have a factor each;
    /// signalling follows civil; vehicle maintenance takes the mean of both. Staff are paid the region's wages and energy
    /// its own prices, so they take no factor here.
    /// </summary>
    public enum CostFamily : byte
    {
        Civil,
        Equipment,
        Signalling,
        VehicleMaintenance,
    }

    /// <summary>One region of the <c>price_factors</c> table: its countries, the region it inherits, and the factors it sets (negative: inherited).</summary>
    public sealed class PriceRegion
    {
        public string Key = string.Empty;
        public string[] Countries = Array.Empty<string>();
        public string Inherits = string.Empty;
        /// <summary>Basis points (10 000 = the EU default price); −1 where the region keeps its parent's.</summary>
        public int CivilBp = -1;
        public int EquipmentBp = -1;
    }

    /// <summary>
    /// Regional price factors (#1385, decided on #1346 costs): every station part, street stop part and signalling item
    /// is priced at the game's 2024 Western European level (X8), and a region multiplies civil works by one factor and
    /// equipment (lifts, escalators, gates, screen doors) by another. From the ruleset's <c>price_factors</c> table; the
    /// region is the one of <see cref="GameSetup.RailCountry"/>. A ruleset may still set any price by hand.
    /// </summary>
    public sealed class PriceFactors
    {
        static PriceFactors s_Current;
        static PriceFactors s_RegionalFrom;
        static PriceFactors s_Regional;
        static string s_RegionalCountry;

        /// <summary>The factors of the game in progress, for its country; never null.</summary>
        public static PriceFactors Current
        {
            get
            {
                PriceFactors rules = s_Current ??= new PriceFactors();
                string country = GameSetup.Current?.RailCountry ?? string.Empty;
                if (country.Length == 0 || rules.m_Regions.Count == 0) return rules;
                if (!ReferenceEquals(s_RegionalFrom, rules) || !string.Equals(s_RegionalCountry, country, StringComparison.Ordinal))
                {
                    s_Regional = rules.ForCountry(country);
                    s_RegionalFrom = rules;
                    s_RegionalCountry = country;
                }

                return s_Regional;
            }
            set => s_Current = value;
        }

        /// <summary>The year every price in these tables is in (X8).</summary>
        public const int PriceYear = 2024;

        /// <summary>Factor on civil works and on equipment, basis points.</summary>
        public int CivilBp = 10_000;
        public int EquipmentBp = 10_000;

        /// <summary>The region these factors were built for, or empty.</summary>
        public string Region { get; private set; } = string.Empty;

        List<PriceRegion> m_Regions = new List<PriceRegion>();

        public IReadOnlyList<PriceRegion> Regions => m_Regions;

        /// <summary>The factor of a cost family, basis points (X7).</summary>
        public int Of(CostFamily family) => family switch
        {
            CostFamily.Equipment => EquipmentBp,
            CostFamily.VehicleMaintenance => (CivilBp + EquipmentBp + 1) / 2,
            _ => CivilBp,
        };

        /// <summary>
        /// A price at the EU level in cents, made regional: <paramref name="equipmentShareBp"/> of it takes the equipment
        /// factor and the rest the civil factor (or the family's factor for <paramref name="family"/> other than civil).
        /// </summary>
        public long Apply(long cents, int equipmentShareBp, CostFamily family = CostFamily.Civil)
        {
            int share = Math.Max(0, Math.Min(10_000, equipmentShareBp));
            long civilPart = cents * (10_000 - share) / 10_000;
            long equipmentPart = cents - civilPart;
            int civilBp = family == CostFamily.Civil ? CivilBp : Of(family);
            return Scale(civilPart, civilBp) + Scale(equipmentPart, EquipmentBp);
        }

        static long Scale(long cents, int bp) => (cents * bp + (cents >= 0 ? 5_000 : -5_000)) / 10_000;

        public PriceFactors Clone()
        {
            var c = (PriceFactors)MemberwiseClone();
            c.m_Regions = new List<PriceRegion>(m_Regions);
            return c;
        }

        /// <summary>Sets the regions; throws <see cref="ArgumentException"/> for a country in two regions, an unknown parent or a loop.</summary>
        public void SetRegions(IEnumerable<PriceRegion> regions)
        {
            var list = regions.ToList();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var countries = new HashSet<string>(StringComparer.Ordinal);
            foreach (PriceRegion r in list)
            {
                if (!keys.Add(r.Key)) throw new ArgumentException($"region '{r.Key}' is named twice");
                foreach (string c in r.Countries)
                {
                    if (!countries.Add(c)) throw new ArgumentException($"country '{c}' is in two price regions");
                }
            }

            foreach (PriceRegion r in list)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal) { r.Key };
                for (string parent = r.Inherits; !string.IsNullOrEmpty(parent);)
                {
                    PriceRegion p = list.Find(x => x.Key == parent) ?? throw new ArgumentException($"region '{r.Key}' inherits '{parent}', which is not a region");
                    if (!seen.Add(p.Key)) throw new ArgumentException($"region '{r.Key}' inherits itself through '{parent}'");
                    parent = p.Inherits;
                }
            }

            m_Regions = list;
        }

        public PriceRegion RegionOf(string country)
        {
            string c = Rail.RailRules.CleanCountry(country);
            if (c.Length == 0) return null;
            return m_Regions.Find(r => Array.IndexOf(r.Countries, c) >= 0);
        }

        /// <summary>The factors of a country's region (its ancestors' first, then its own); these factors when it has none.</summary>
        public PriceFactors ForCountry(string country)
        {
            PriceRegion region = RegionOf(country);
            if (region == null) return this;
            var chain = new List<PriceRegion>();
            for (PriceRegion r = region; r != null; r = string.IsNullOrEmpty(r.Inherits) ? null : m_Regions.Find(x => x.Key == r.Inherits))
            {
                chain.Insert(0, r);
            }

            PriceFactors result = Clone();
            foreach (PriceRegion r in chain)
            {
                if (r.CivilBp >= 0) result.CivilBp = r.CivilBp;
                if (r.EquipmentBp >= 0) result.EquipmentBp = r.EquipmentBp;
            }

            result.Region = region.Key;
            return result;
        }
    }
}
