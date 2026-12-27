using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// Which parts of a ready-made terminal get the mark for dangerous goods (#1728): all that can have it, but one that would
    /// then stand too near another of its parts, as a shed does by its dock once a mod has dangerous packaged goods.
    /// </summary>
    public static class PresetMarks
    {
        /// <summary>For each part, in the order they are declared, whether it has the mark. It keeps its distance from parts without one too.</summary>
        /// <param name="without">Each part as a site without the mark; a gate has no goods.</param>
        /// <param name="with">The same with it.</param>
        public static bool[] Of(IReadOnlyList<HazardSite> without, IReadOnlyList<HazardSite> with)
        {
            var marked = new bool[with.Count];
            // Racks and tanks are dangerous with or without a mark, and food keeps its distance from the start.
            var sites = new List<HazardSite>(without);
            for (int i = 0; i < marked.Length; i++)
            {
                HazardSite site = with[i];
                sites.RemoveAt(i);
                marked[i] = site.Classes == without[i].Classes || !HazardZones.Site(site, sites).IsRefused;
                sites.Insert(i, marked[i] ? site : without[i]);
            }

            return marked;
        }
    }
}
