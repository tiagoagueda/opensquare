using System;
using System.Collections.Generic;
using OpenSquare.Core.Services;

namespace OpenSquare.Core.Politics
{
    /// <summary>What the city lacks of one service (#1868): a category, and the kind of client counted.</summary>
    public sealed class ServiceNeed
    {
        public string CategoryId;
        public ServiceDemand Demand;

        /// <summary>Clients no building serves: people, households, pupils, cases and prisoners waiting for room, items of mail a month sorted elsewhere.</summary>
        public long Unmet;

        /// <summary>How many one building would take: the smallest type on offer with room for them all, else the largest; 0 for one without a limit.</summary>
        public int Capacity;

        /// <summary>The need in buildings, basis points (10 000: one building full): what needs of different kinds are compared by.</summary>
        public long BuildingsBp => Capacity <= 0 ? 10_000 : Unmet > long.MaxValue / 10_000 ? long.MaxValue : Unmet * 10_000 / Capacity;
    }

    /// <summary>
    /// What the city lacks of the services the town does not build itself
    /// (#1868): the state's, which the state builds and the AI mayor asks it
    /// for, and a private company's. Every kind of demand counts: the homes no
    /// building serves, and for the services that serve the city as a whole
    /// what their own books leave over (<see cref="CityWide"/>). Unity-free
    /// and deterministic: needs of a size go by category id, then demand.
    /// </summary>
    public static class ServiceNeeds
    {
        /// <summary>A service for the whole city is worth a building when a tenth of one would be filled, one in so many.</summary>
        public const int WorthOneIn = 10;

        /// <summary>Whether a demand is the whole city's, with no home as its client.</summary>
        public static bool IsCityWide(ServiceDemand demand)
        {
            switch (demand)
            {
                case ServiceDemand.Cases:
                case ServiceDemand.Inmates:
                case ServiceDemand.Graves:
                case ServiceDemand.Cremations:
                case ServiceDemand.Mail:
                case ServiceDemand.Waste:
                case ServiceDemand.Evacuees:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// What is left over of a city-wide demand, by last month's books:
        /// cases the courts elsewhere hear for the city (all without one of its own, else the
        /// arrests it has no room for, #1867), and more than a month's work waiting at its own; prisoners held elsewhere, or beyond
        /// its prisons' places with the sentences suspended for want of them;
        /// mail sorted out of town. 0 for the others: undertakers, waste and
        /// shelters keep no count of what the city lacks.
        /// </summary>
        public static long CityWide(ServiceDemand demand, JusticeLedger justice, PostalLedger post)
        {
            switch (demand)
            {
                case ServiceDemand.Cases:
                    if (justice == null || justice.Month == 0) return 0;
                    return justice.Last.HeardElsewhere + (justice.Last.CourtStandIn ? (long)justice.Backlog : Math.Max(0, justice.Backlog - justice.Last.CourtCases));
                case ServiceDemand.Inmates:
                    if (justice == null || justice.Month == 0) return 0;
                    return justice.Last.PrisonStandIn ? justice.Inmates : Math.Max(0, justice.Inmates - justice.Last.PrisonPlaces) + (long)justice.Last.Suspended;
                case ServiceDemand.Mail:
                    if (post == null) return 0;
                    return Math.Max(0, post.MailThisMonth - post.UnservedThisMonth) / 100 * (10_000 - post.SortedShareBp) / 100;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// What is lacking and worth a building, the largest first.
        /// </summary>
        /// <param name="offered">The types of a category that could be put up now, none for a category that is not asked about.</param>
        /// <param name="served">Whether a building of a category serves a home.</param>
        /// <param name="cityWide">What is left over of a city-wide demand (<see cref="CityWide"/>).</param>
        public static List<ServiceNeed> Rank(ServiceRegistry registry, IReadOnlyList<ServiceSite> sites, Func<string, IReadOnlyList<ServiceType>> offered,
            Func<ServiceSite, string, bool> served, Func<ServiceDemand, long> cityWide)
        {
            var needs = new List<ServiceNeed>();
            if (registry == null || sites == null || offered == null || served == null) return needs;
            foreach (ServiceCategory category in registry.Categories)
            {
                IReadOnlyList<ServiceType> types = offered(category.Id);
                if (types == null || types.Count == 0) continue;
                var byDemand = new SortedDictionary<ServiceDemand, List<ServiceType>>();
                foreach (ServiceType t in types)
                {
                    if (!byDemand.TryGetValue(t.Demand, out List<ServiceType> same)) byDemand[t.Demand] = same = new List<ServiceType>();
                    same.Add(t);
                }

                foreach (KeyValuePair<ServiceDemand, List<ServiceType>> kind in byDemand)
                {
                    bool whole = IsCityWide(kind.Key);
                    long unmet = 0;
                    if (whole) unmet = Math.Max(0, cityWide?.Invoke(kind.Key) ?? 0);
                    else
                    {
                        foreach (ServiceSite s in sites)
                        {
                            int d = s.DemandFor(kind.Key);
                            if (d > 0 && !served(s, category.Id)) unmet += d;
                        }
                    }

                    if (unmet <= 0) continue;
                    ServiceType one = MayorPlanner.PickType(kind.Value, (int)Math.Min(int.MaxValue, unmet), t => 0, 0, new Ideology(), unlimitedMoney: true);
                    var need = new ServiceNeed { CategoryId = category.Id, Demand = kind.Key, Unmet = unmet, Capacity = one?.Capacity ?? 0 };
                    if (whole ? unmet * WorthOneIn >= need.Capacity : unmet >= MayorPlanner.MinUnserved) needs.Add(need);
                }
            }

            needs.Sort((a, b) => a.BuildingsBp != b.BuildingsBp ? b.BuildingsBp.CompareTo(a.BuildingsBp)
                : a.CategoryId != b.CategoryId ? string.CompareOrdinal(a.CategoryId, b.CategoryId) : a.Demand.CompareTo(b.Demand));
            return needs;
        }
    }
}
