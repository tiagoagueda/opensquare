using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>What a private company's direct-current links bring in and cost a month (issue #1756), as they ran at the last solve.</summary>
    public struct PowerLinkMonth
    {
        /// <summary>Its share of what its links earn, and what keeping up its stations and drawn cables costs, cents.</summary>
        public long RentCents, UpkeepCents;

        /// <summary>Its converter stations, and the metres of cable drawn for it (one in a tunnel belongs to the tunnel).</summary>
        public int Stations;
        public double CableMetres;

        /// <summary>What arrives over the links it has a station of, watts.</summary>
        public long CarriedW;
    }

    /// <summary>
    /// Private companies with direct-current links (issue #1756, docs/design/NETWORKS.md "Direct-current links"): whose each
    /// converter station and drawn cable is (<see cref="PowerLinkOwned"/>), what a company may build, and its month in its
    /// books. A link earns the difference in price between its two ends, half of it to the owner of either station, as two
    /// grid operators share an interconnector: a company that has both keeps it all, and the half of a station outside the
    /// map stays with the operator there. What no company owns belongs to whoever the ruleset gives the national grid.
    /// </summary>
    public static class PowerLinkCompanies
    {
        /// <summary>The company's id that owns a station or cable, as after <c>power_link:</c>, or null.</summary>
        public static string OwnerOf(EntityManager em, Entity thing) =>
            thing != Entity.Null && em.HasComponent<PowerLinkOwned>(thing) ? em.GetComponentData<PowerLinkOwned>(thing).Operator.ToString() : null;

        /// <summary>Gives a station or cable to a company, or back to the layer's owner when <paramref name="id"/> is empty.</summary>
        public static void Give(EntityManager em, Entity thing, string id)
        {
            bool has = em.HasComponent<PowerLinkOwned>(thing);
            if (string.IsNullOrEmpty(id))
            {
                if (has) em.RemoveComponent<PowerLinkOwned>(thing);
                return;
            }

            var owned = new PowerLinkOwned { Operator = new FixedString64Bytes(id) };
            if (has) em.SetComponentData(thing, owned);
            else em.AddComponentData(thing, owned);
        }

        /// <summary>The organisation that owns <c>power_link:</c><paramref name="id"/>, or null (none, or the scenario editor).</summary>
        public static OrganisationDefinition CompanyOf(string id) =>
            string.IsNullOrEmpty(id) || id.Length > TelecomCompanies.MaxIdLength ? null : CompanyBooks.Definition?.OwnerOf(Owners.PowerLink(id));

        /// <summary>The id <paramref name="org"/>'s <c>owns</c> names, or null.</summary>
        public static string OperatorOf(OrganisationDefinition org) => TelecomCompanies.IdOwned(org, Owners.PowerLinkKind);

        /// <summary>The links' company <paramref name="player"/> has an office of that gives <paramref name="permission"/>, or null.</summary>
        public static string OperatorPlayedBy(int player, string permission) => TelecomCompanies.PlayedBy(player, permission, Owners.PowerLinkKind);

        // ------------------------------------------------------------ what it may build

        /// <summary>Whether a company builds facilities of this type: converter stations, and the way to one outside the map.</summary>
        public static bool Builds(FacilityType type) => type != null && (type.Role == FacilityRole.Converter || IsLanding(type));

        /// <summary>Whether a company lays lines of this type: direct-current cables.</summary>
        public static bool Builds(LineType type) => type != null && type.DirectCurrent;

        /// <summary>A landing: the station it stands for is the operator's outside the map, so it is no company's here.</summary>
        public static bool IsLanding(FacilityType type) => type != null && type.Role == FacilityRole.OutsideConnection && type.DirectCurrent;

        // TRANSLATORS: Why a private company that runs direct-current power links (as between two countries) may not build something
        static readonly string s_NotIts = Translations.Mark("A link company builds converter stations and direct-current cables.");

        /// <summary>Why a company may not build this anywhere now, or null.</summary>
        public static string TypeRefusal(EntityManager em, FacilityType type)
        {
            if (!Builds(type)) return s_NotIts;
            if (!UtilityEditor.Unlocked(em, type.Kind)) return Translations.Mark("Not unlocked yet in this scenario.");
            return UtilityEditor.GameYear(em) is int year && !UtilityCatalog.Available(type, year) ? UtilityEditor.NotInService : null;
        }

        /// <summary>Why a company may not lay this anywhere now, or null.</summary>
        public static string TypeRefusal(EntityManager em, LineType type)
        {
            if (!Builds(type)) return s_NotIts;
            if (!UtilityEditor.Unlocked(em, type.Kind)) return Translations.Mark("Not unlocked yet in this scenario.");
            return UtilityEditor.GameYear(em) is int year && !UtilityCatalog.Available(type, year) ? UtilityEditor.NotInService : null;
        }

        /// <summary>Why a company may not place this here, or null. The command and the tool's preview use it.</summary>
        public static string CheckFacility(EntityManager em, FacilityType type, float3 position)
        {
            if (TypeRefusal(em, type) is string refused) return refused;

            if (Core.Terrain.MapSession.HasMap &&
                Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(Core.Terrain.MapSession.Current, position.xz, Core.Terrain.Layers.ProtectedBuilding.Utility, false) is string reserve)
            {
                return reserve;
            }

            // The ruleset's owner of the national grid does not bind a private company; the ground does.
            return UtilityEditor.CheckFacility(em, type, position, editor: true);
        }

        /// <summary>Why a company may not lay this here, or null.</summary>
        public static string CheckLine(EntityManager em, LineType type, float3 from, float3 to) =>
            TypeRefusal(em, type) ?? UtilityEditor.CheckLine(em, type, from, to, editor: true);

        /// <summary>
        /// The converter stations and drawn direct-current cables that make up the link of the station
        /// <paramref name="station"/>, as the last solve found it: its two stations and its own cables, also where another
        /// link shares a joint with it. One that is no link yet has what its cables reach, as far as they are its owner's
        /// and no other link's.
        /// </summary>
        public static List<Entity> LinkOf(EntityManager em, Entity station)
        {
            var things = new List<Entity>();
            var points = new HashSet<Entity>();
            void Reach(Entity facility)
            {
                if (facility == Entity.Null || !em.Exists(facility) || !em.HasComponent<UtilityFacility>(facility)) return;
                UtilityFacility f = em.GetComponentData<UtilityFacility>(facility);
                FacilityType type = UtilityCatalog.Facility(f.Type.ToString());
                if (!Builds(type)) return;
                if (!IsLanding(type) && !things.Contains(facility)) things.Add(facility);
                if (f.PointA != Entity.Null) points.Add(f.PointA);
                if (f.PointB != Entity.Null) points.Add(f.PointB);
            }

            Reach(station);
            if (UtilityStatus.Converters.TryGetValue(station, out (ConverterState state, int link) at) && at.link >= 0 && at.link < UtilityStatus.DirectLinks.Count)
            {
                DirectLinkStatus link = UtilityStatus.DirectLinks[at.link];
                Reach(link.StationA);
                Reach(link.StationB);
                foreach (Entity cable in link.Cables ?? System.Array.Empty<Entity>())
                {
                    if (em.Exists(cable) && em.HasComponent<UtilityLine>(cable)) things.Add(cable);   // since the solve it may be gone
                }

                return things;
            }

            string owner = OwnerOf(em, station);
            var others = new HashSet<Entity>();
            foreach (DirectLinkStatus link in UtilityStatus.DirectLinks) others.UnionWith(link.Cables ?? System.Array.Empty<Entity>());
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityLine> lines = query.ToComponentDataArray<UtilityLine>(Allocator.Temp);
            var cables = new List<int>();
            for (int i = 0; i < lines.Length; i++)
            {
                if (UtilityCatalog.Line(lines[i].Type.ToString())?.DirectCurrent == true && !others.Contains(entities[i]) && OwnerOf(em, entities[i]) == owner) cables.Add(i);
            }

            for (bool more = true; more;)
            {
                more = false;
                for (int k = cables.Count - 1; k >= 0; k--)
                {
                    UtilityLine l = lines[cables[k]];
                    if (!points.Contains(l.A) && !points.Contains(l.B)) continue;
                    points.Add(l.A);
                    points.Add(l.B);
                    things.Add(entities[cables[k]]);
                    cables.RemoveAt(k);
                    more = true;
                }
            }

            return things;
        }

        // ------------------------------------------------------------ its month

        /// <summary>Company <paramref name="id"/>'s month as its links ran at the last solve.</summary>
        public static PowerLinkMonth Month(EntityManager em, string id)
        {
            var month = new PowerLinkMonth();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>(), ComponentType.ReadOnly<PowerLinkOwned>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    FacilityType type = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(e).Type.ToString());
                    if (type == null || OwnerOf(em, e) != id) continue;
                    month.UpkeepCents += UtilityCosts.FacilityMonth(new FacilityRun { Type = type }).TotalCents;
                    month.Stations++;
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>(), ComponentType.ReadOnly<PowerLinkOwned>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    UtilityLine line = em.GetComponentData<UtilityLine>(e);
                    LineType type = UtilityCatalog.Line(line.Type.ToString());
                    if (type == null || OwnerOf(em, e) != id) continue;
                    month.UpkeepCents += UtilityCosts.LineUpkeepCents(type, line.Length, RoadCostRules.Current);
                    month.CableMetres += line.Length;
                }
            }

            foreach (DirectLinkStatus link in UtilityStatus.DirectLinks)
            {
                bool a = Has(em, link.StationA, id), b = Has(em, link.StationB, id);
                if (a) month.RentCents += HalfRentMonth(link);
                if (b) month.RentCents += HalfRentMonth(link);
                if (a || b) month.CarriedW += math.abs(link.Flow.Delivered);
            }

            return month;
        }

        static bool Has(EntityManager em, Entity station, string id) => em.Exists(station) && OwnerOf(em, station) == id;

        /// <summary>What the owner of one station gets of what <paramref name="link"/> earns in a month at this rate, cents.</summary>
        static long HalfRentMonth(in DirectLinkStatus link) => (long)(link.RentCentsPerHour * UtilityCosts.HoursPerMonth / 2);

        /// <summary>
        /// What the town's own converter stations earn in a month, cents: only where the ruleset gives the municipality the
        /// national grid and it runs it itself. The state's links are not on the town's books.
        /// </summary>
        public static long TownRentMonth(EntityManager em)
        {
            if (UtilityStatus.DirectLinks.Count == 0) return 0;
            UtilityRules rules = UtilityRules.Current;
            UtilityNetworks networks = UtilityEditor.GetNetworks(em);
            long cents = 0;
            foreach (DirectLinkStatus link in UtilityStatus.DirectLinks)
            {
                foreach (Entity station in new[] { link.StationA, link.StationB })
                {
                    if (!em.Exists(station) || !em.HasComponent<UtilityFacility>(station) || OwnerOf(em, station) != null) continue;
                    FacilityType type = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(station).Type.ToString());
                    if (type != null && UtilityCosts.CityPays(type.Layer, type.Role, rules, layer => networks.Operator(layer, rules))) cents += HalfRentMonth(link);
                }
            }

            return cents;
        }

        /// <summary>Books month <paramref name="ended"/> to each company with links that keeps books and is not settled for it yet.</summary>
        internal static void BookMonth(EntityManager em, GovernanceDefinition d, int ended)
        {
            foreach (OrganisationDefinition org in d.Organisations)
            {
                string id = OperatorOf(org);
                CompanyBook book = id == null ? null : CompanyAccounts.Current.Of(org.Id);
                if (book == null || book.SettledMonth >= ended) continue;
                PowerLinkMonth month = Month(em, id);
                CompanyBooks.Book(org, ended, CompanyMoney.Billing, month.RentCents);
                CompanyBooks.Book(org, ended, CompanyMoney.Upkeep, month.UpkeepCents);
            }
        }

        /// <summary>A company gone insolvent: its stations and cables pass to whoever the ruleset gives the national grid, and go on carrying power.</summary>
        internal static void WindUp(EntityManager em, OrganisationDefinition org)
        {
            var gone = new List<Entity>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PowerLinkOwned>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (org.OwnsKey(Owners.PowerLink(OwnerOf(em, e)))) gone.Add(e);
                }
            }

            foreach (Entity e in gone) em.RemoveComponent<PowerLinkOwned>(e);
            if (gone.Count > 0) UtilityEditor.Bump(em);
        }
    }
}
