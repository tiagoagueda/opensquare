using System;
using System.Collections.Generic;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// One look of speed limit signs (issue #829): the units its numbers are
    /// in, the models of its signs, which limits it has a sign for, and
    /// whether it has plates for the entry to a speed zone. Region kits and
    /// sign conventions (<see cref="SignConvention"/>) are where they come from. Pure.
    /// </summary>
    public sealed class SpeedSignStyle
    {
        /// <summary>The style's id, such as "vienna" or "us".</summary>
        public string Id { get; }

        /// <summary>The units the numbers on the signs are in.</summary>
        public UnitSystem Units { get; }

        /// <summary>The full model id of a limit sign, before the number: "core.europe-signs/speed-limit-".</summary>
        public string ModelPrefix { get; }

        /// <summary>The limits there is a sign for, in the style's units.</summary>
        public IReadOnlyCollection<int> Limits => m_Limits;

        /// <summary>The full model id of a zone entry plate, before the number; null where the style has none.</summary>
        public string ZonePrefix { get; }

        /// <summary>The limits there is a zone entry plate for, in the style's units.</summary>
        public IReadOnlyCollection<int> ZoneLimits => m_ZoneLimits;

        readonly HashSet<int> m_Limits, m_ZoneLimits;

        /// <summary>
        /// Whether the region's convention signs a lane's own limit (issue #923): a sign for each
        /// lane signed otherwise than its road, where the road is entered. False: lanes keep their
        /// limits unsigned, and only the road's is shown.
        /// </summary>
        public bool LaneSigns { get; set; }

        public SpeedSignStyle(string id, UnitSystem units, string modelPrefix, IEnumerable<int> limits, string zonePrefix = null, IEnumerable<int> zoneLimits = null)
        {
            Id = id;
            Units = units;
            ModelPrefix = modelPrefix;
            m_Limits = new HashSet<int>(limits);
            ZonePrefix = zonePrefix;
            m_ZoneLimits = new HashSet<int>(zoneLimits ?? Array.Empty<int>());
        }

        /// <summary>The limit in the style's units when it is a whole number there with a sign for it, else 0.</summary>
        public int Whole(float metresPerSecond)
        {
            double shown = RoadSpeedSteps.ToDisplay(metresPerSecond, Units);
            int whole = (int)Math.Round(shown);
            return Math.Abs(shown - whole) <= 0.2 && m_Limits.Contains(whole) ? whole : 0;
        }

        /// <summary>The model of the sign for a limit, m/s, or null where the style has none.</summary>
        public string ModelFor(float metresPerSecond)
        {
            int whole = Whole(metresPerSecond);
            return whole == 0 ? null : ModelPrefix + whole;
        }

        /// <summary>
        /// The model of the plate for entering a zone with this limit, or null:
        /// the style has plates, the limit has one, and every road at the
        /// junction it comes from has a higher limit.
        /// </summary>
        public string ZoneModelFor(float metresPerSecond, IReadOnlyList<float> others)
        {
            if (ZonePrefix == null || others == null || others.Count == 0) return null;
            int whole = Whole(metresPerSecond);
            if (whole == 0 || !m_ZoneLimits.Contains(whole)) return null;
            foreach (float other in others)
            {
                if (other <= metresPerSecond + 0.05f) return null;
            }

            return ZonePrefix + whole;
        }
    }

    /// <summary>
    /// Which speed signs a game shows (issue #829). The region picks the
    /// convention (#962): the region kit in force gives its own signs or names
    /// a <see cref="SignConvention"/> of a package, and the player's units only
    /// choose between a convention's km/h and mph sets. Without a kit, or with
    /// one that says nothing, the default convention of <see cref="SignConventions"/>;
    /// only on an invented map without a kit do the player's units choose the convention.
    /// </summary>
    public static class SpeedSignStyles
    {
        /// <summary>
        /// The Vienna Convention's red ring in km/h, with zone plates: what is shown while no package
        /// gives a convention. The game's own copy is data, <c>core.europe-signs/signs/vienna.toml</c>.
        /// </summary>
        public static readonly SpeedSignStyle Vienna = new SpeedSignStyle(
            "vienna", UnitSystem.Metric, "core.europe-signs/speed-limit-", new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130 },
            "core.europe-signs/zone-", new[] { 20, 30, 40, 50 }) { LaneSigns = true };

        /// <summary>The signs of the running game, for a player who reads limits in <paramref name="units"/>.</summary>
        public static SpeedSignStyle InForce(UnitSystem units)
        {
            Regions.RegionKit kit = Regions.RegionKitCatalog.InForce;
            return For(kit, kit != null ? units : Regions.RegionKitCatalog.SignUnits(units));
        }

        /// <summary>
        /// The signs of a place with this kit (null: none) for a player who reads limits in
        /// <paramref name="units"/>. A kit's own signs or convention are shown whatever the units: signs
        /// belong to the place. A kit with neither is signed by the default convention in the kit's units.
        /// </summary>
        public static SpeedSignStyle For(Regions.RegionKit kit, UnitSystem units, SignConventions conventions = null)
        {
            conventions = conventions ?? SignConventions.Current;
            if (kit == null) return conventions.Default(units);
            return kit.Signs ?? conventions.Get(kit.Convention)?.Nearest(units) ?? conventions.Default(kit.Units);
        }
    }
}
