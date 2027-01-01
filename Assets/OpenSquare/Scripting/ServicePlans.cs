using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Where the services the town does not build itself are lacking, and a
    /// building for a need (#1868): read by the state for its projects
    /// (<see cref="StateProjectSystem"/>), by the AI mayor for what it asks of
    /// the state and by the companies of private services
    /// (<see cref="PrivateServiceSystem"/>). Only saved state is read, so
    /// loads, replays and every machine plan the same.
    /// </summary>
    sealed class ServicePlans
    {
        readonly EntityManager m_Em;
        readonly List<ServiceSite> m_Sites;
        readonly ServiceCoverageMap m_Coverage;

        /// <summary>A building with less than this share of its staff at work needs people, not another building beside it.</summary>
        const int EnoughStaffBp = 5_000;

        /// <summary>The services, and the kinds of client, with an open building that short of staff: nothing more is built for them.</summary>
        readonly HashSet<(string category, ServiceDemand demand)> m_ShortOfStaff = new HashSet<(string, ServiceDemand)>();

        /// <summary>What is lacking, the largest need first (<see cref="ServiceNeeds.Rank"/>).</summary>
        public readonly List<ServiceNeed> Needs;

        /// <param name="today">A category with a building put up in the <see cref="AiMayorSystem.RecentBuildDays"/> before it waits for the next assignment of homes.</param>
        /// <param name="wanted">The categories asked about.</param>
        public ServicePlans(EntityManager em, int today, Func<string, bool> wanted)
        {
            m_Em = em;
            m_Sites = ServiceMonthSystem.Sites(em);
            m_Coverage = ServiceBuildings.Coverage(em);
            ServiceRegistry registry = ServiceRegistry.Current;
            var recent = new HashSet<string>(StringComparer.Ordinal);
            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                if (!(registry.Find(b.TypeKey) is ServiceType t)) continue;
                if (today - b.BuiltDay < AiMayorSystem.RecentBuildDays) recent.Add(t.CategoryId);
                if (b.Open && b.StaffingBp < EnoughStaffBp) m_ShortOfStaff.Add((t.CategoryId, t.Demand));
            }

            JusticeLedger justice = JusticeStore.Of(em);
            PostalLedger post = PostalStore.Of(em);
            Needs = ServiceNeeds.Rank(registry, m_Sites, id => wanted(id) && !recent.Contains(id) ? Offered(id) : null, (s, id) => m_Coverage.ServedBy(s.X, s.Z, id) != 0,
                demand => ServiceNeeds.CityWide(demand, justice, post));
        }

        /// <summary>The types of a category that can be put up today and take clients (an ambulance station takes none, so it meets no need of homes): shown in the game's regions, theirs first (#962), with a model on offer if they have any, and no contested project.</summary>
        List<ServiceType> Offered(string categoryId)
        {
            var types = new List<ServiceType>();
            foreach (ServiceType t in ServiceRegistry.Current.TypesOf(categoryId))
            {
                if (t.Capacity <= 0 || m_ShortOfStaff.Contains((t.CategoryId, t.Demand))) continue;
                if (ContestedProjects.Listed(ContestedProjects.OfService(t.Id))) continue;
                if (t.AssetIds.Count == 0 || ServiceSiteCheck.AssetOf(t) != null) types.Add(t);
            }

            Core.Regions.ServiceRegions.Filter(types, true);
            return types;
        }

        /// <summary>
        /// A building for a need, no dearer than <paramref name="moneyCents"/>,
        /// on a free site on a road (<see cref="ServiceSiteCheck.Free"/>) near
        /// the homes that lack it, or for the whole city near where most people
        /// live. False when nothing can be paid for or nowhere is free.
        /// </summary>
        public bool TryPlan(ServiceNeed need, long moneyCents, out ServiceType type, out string service, out ServiceSpot spot)
        {
            type = null;
            service = null;
            spot = default;
            List<ServiceType> types = Offered(need.CategoryId);
            types.RemoveAll(t => t.Demand != need.Demand);
            if (types.Count == 0) return false;
            bool whole = ServiceNeeds.IsCityWide(need.Demand);
            if (!MayorPlanner.TryPickCentre(m_Sites, s => whole || m_Coverage.ServedBy(s.X, s.Z, need.CategoryId) == 0, whole ? ServiceDemand.Residents : need.Demand,
                    whole ? 1_000f : types[0].RangeMetres * 0.5f, out float x, out float z, out int reached) || !whole && reached < MayorPlanner.MinUnserved)
            {
                return false;
            }

            int clients = whole ? (int)Math.Min(int.MaxValue, need.Unmet) : reached;
            type = MayorPlanner.PickType(types, clients, t => t.BuildCostCents, moneyCents, new Ideology());
            if (type == null) return false;
            CatalogAsset asset = ServiceSiteCheck.AssetOf(type);
            service = ServiceSiteCheck.NameOf(type, asset);
            foreach (ServiceSpot free in ServiceSiteCheck.Free(m_Em, asset, new float2(x, z), ServiceSiteCheck.CityRings))
            {
                spot = free;
                return true;
            }

            return false;
        }
    }
}
