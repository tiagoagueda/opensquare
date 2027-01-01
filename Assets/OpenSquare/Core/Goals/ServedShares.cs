using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Services;

namespace OpenSquare.Core.Goals
{
    /// <summary>
    /// The served-share statistics (issue #651, docs/RULESETS.md
    /// "Statistics"): of the people a service category looks after (pupils of
    /// that level for a school, residents for a clinic), the share whose home
    /// a building of the category serves, with a place free. "Served" is what
    /// the monthly assignment decided (<see cref="ServiceCoverageMap.ServedBy"/>);
    /// a home built since then counts as served when an open building reaches
    /// it. Unity-free and in whole numbers, so every machine gets the same
    /// share from the same saved state.
    /// </summary>
    public static class ServedShares
    {
        /// <summary>The statistics and the service category each one measures.</summary>
        public static readonly IReadOnlyList<(string stat, string category)> Stats = new[]
        {
            ("served_primary_school", "education.primary"),
            ("served_secondary_school", "education.secondary"),
            ("served_health", "health"),
            ("served_fire", "fire"),
            ("served_police", "police"),
        };

        /// <summary>
        /// Who a category looks after, from its first type in the registry that
        /// takes people from their homes (the types of one category take the
        /// same clients, but a post office's category has sorting centres
        /// too), else from its first type; null when the loaded packages have
        /// no type of it.
        /// </summary>
        public static ServiceDemand? DemandOf(ServiceRegistry registry, string categoryId)
        {
            if (registry == null || categoryId == null) return null;
            ServiceDemand? first = null;
            foreach (ServiceType t in registry.Types)
            {
                if (t.CategoryId != categoryId) continue;
                if (CoveragePreview.ComesFromHomes(t.Demand)) return t.Demand;
                first ??= t.Demand;
            }

            return first;
        }

        /// <summary>
        /// The clients a home has for each of the registry's categories, in
        /// their order, by <see cref="DemandOf"/>: what the screens that count
        /// who is served ask for each home.
        /// </summary>
        public static Func<ServiceSite, int>[] ClientsByCategory(ServiceRegistry registry)
        {
            var clients = new Func<ServiceSite, int>[registry?.Categories.Count ?? 0];
            for (int i = 0; i < clients.Length; i++)
            {
                ServiceDemand? demand = DemandOf(registry, registry.Categories[i].Id);
                clients[i] = s => demand == null ? 0 : s.DemandFor(demand.Value);
            }

            return clients;
        }

        /// <summary>
        /// The share of the category's clients that it serves, 0 to 10 000.
        /// 0 when there is nobody to serve, no such category, or no map yet:
        /// a goal is never met by an empty town.
        /// </summary>
        public static int ShareBp(ServiceCoverageMap map, IReadOnlyList<ServiceSite> sites, string categoryId)
        {
            if (map == null || sites == null) return 0;
            ServiceDemand? demand = DemandOf(map.Registry, categoryId);
            if (demand == null) return 0;
            long all = 0, served = 0;
            foreach (ServiceSite s in sites)
            {
                int clients = s.DemandFor(demand.Value);
                if (clients <= 0) continue;
                all += clients;
                if (map.ServedBy(s.X, s.Z, categoryId) != 0) served += clients;
            }

            return all == 0 ? 0 : (int)EconomyMath.MulDiv(EconomyMath.BasisPoints, served, all);
        }
    }
}
