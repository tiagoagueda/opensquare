namespace OpenSquare.Core.Utilities
{
    /// <summary>Which water a facility that must stand by water may use (issue #1813).</summary>
    public static class WaterSites
    {
        /// <summary>
        /// Whether water, <paramref name="tidal"/> (the sea and what lies level
        /// with it) or not, is what <paramref name="site"/> asks for: rivers,
        /// lakes and reservoirs give fresh water, the sea never does.
        /// </summary>
        public static bool Accepts(SiteRequirement site, bool tidal) => site switch
        {
            SiteRequirement.Sea or SiteRequirement.OpenSea => tidal,
            SiteRequirement.FreshWater or SiteRequirement.River or SiteRequirement.Lake or SiteRequirement.Reservoir => !tidal,
            _ => true,
        };
    }
}
