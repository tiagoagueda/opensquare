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
    /// <summary>
    /// Private telecom operators (issue #1412, docs/design/NETWORKS.md "A
    /// private telecom operator"): what one may build and whose each thing is
    /// (<see cref="TelecomOwned"/>), its month in its company's books, and what
    /// becomes of its network when the company goes insolvent. While no
    /// company owns anything, telecommunications work as without this.
    /// </summary>
    public static class TelecomCompanies
    {
        /// <summary>The longest operator id a mast or cable can carry (<see cref="TelecomOwned.Operator"/>).</summary>
        public const int MaxIdLength = 60;

        /// <summary>The operator that owns a facility or line, or null (whoever the ruleset gives its layer).</summary>
        public static string OwnerOf(EntityManager em, Entity thing) =>
            thing != Entity.Null && em.HasComponent<TelecomOwned>(thing) ? em.GetComponentData<TelecomOwned>(thing).Operator.ToString() : null;

        /// <summary>Gives a facility or line to an operator.</summary>
        public static void Give(EntityManager em, Entity thing, string operatorId)
        {
            var owned = new TelecomOwned { Operator = new FixedString64Bytes(operatorId) };
            if (em.HasComponent<TelecomOwned>(thing)) em.SetComponentData(thing, owned);
            else em.AddComponentData(thing, owned);
        }

        /// <summary>The company that owns operator <paramref name="operatorId"/>, or null (no such company, or the scenario editor).</summary>
        public static OrganisationDefinition CompanyOf(string operatorId) =>
            string.IsNullOrEmpty(operatorId) || operatorId.Length > MaxIdLength ? null : CompanyBooks.Definition?.OwnerOf(Owners.TelecomOperator(operatorId));

        /// <summary>The operator <paramref name="org"/> runs, or null: the id its <c>owns</c> names.</summary>
        public static string OperatorOf(OrganisationDefinition org) => IdOwned(org, Owners.TelecomOperatorKind);

        /// <summary>The one id of an owner kind that <paramref name="org"/>'s <c>owns</c> names, or null.</summary>
        internal static string IdOwned(OrganisationDefinition org, string kind)
        {
            if (org == null) return null;
            string prefix = kind + ":";
            foreach (string pattern in org.Owns)
            {
                if (pattern.StartsWith(prefix, StringComparison.Ordinal) && !pattern.EndsWith("*", StringComparison.Ordinal)) return pattern.Substring(prefix.Length);
            }

            return null;
        }

        /// <summary>The operator whose company <paramref name="player"/> has an office of that gives <paramref name="permission"/>, or null.</summary>
        public static string OperatorPlayedBy(int player, string permission) => PlayedBy(player, permission, Owners.TelecomOperatorKind);

        /// <summary>The same for the companies of any owner kind.</summary>
        internal static string PlayedBy(int player, string permission, string kind)
        {
            GovernanceState state = GovernanceSession.Current;
            if (state == null || CompanyBooks.Definition == null) return null;
            foreach (OrganisationDefinition org in state.OrganisationsOf(player))
            {
                string id = IdOwned(org, kind);
                if (id != null && state.AllowsOn(player, permission, GovernedPlace.Anywhere, new[] { kind + ":" + id }, out _)) return id;
            }

            return null;
        }

        // ------------------------------------------------------------ what it may build

        /// <summary>Whether an operator builds facilities of this type: phone masts, and the exchange that joins its cables to the backbone.</summary>
        public static bool Builds(FacilityType type) =>
            type != null && ((type.Role == FacilityRole.Transmitter && !type.Television) || IsExchange(type));

        /// <summary>Whether an operator lays lines of this type: fibre.</summary>
        public static bool Builds(LineType type) => type != null && type.Kind == UtilityKind.Fibre;

        /// <summary>A fibre exchange: the company pays for it, but it is part of the backbone and stays its owner's.</summary>
        public static bool IsExchange(FacilityType type) => type != null && type.Kind == UtilityKind.Fibre && type.Role == FacilityRole.OutsideConnection;

        /// <summary>Why an operator may not build this anywhere now, or null.</summary>
        public static string TypeRefusal(EntityManager em, FacilityType type)
        {
            if (!Builds(type)) return Translations.Mark("A telecom company builds phone masts, fibre cables and their exchanges.");
            if (!UtilityEditor.Unlocked(em, type.Kind)) return Translations.Mark("Not unlocked yet in this scenario.");
            if (UtilityEditor.GameYear(em) is int year && !UtilityCatalog.Available(type, year)) return UtilityEditor.NotInService;
            if (IsExchange(type) && UtilityRules.Current.Layer(type.Layer).Owner == UtilityOwner.Municipal)
            {
                return Translations.Mark("The backbone here is the town's: ask the town for an exchange.");
            }

            return null;
        }

        /// <summary>Why an operator may not lay this anywhere now, or null.</summary>
        public static string TypeRefusal(EntityManager em, LineType type)
        {
            if (!Builds(type)) return Translations.Mark("A telecom company builds phone masts, fibre cables and their exchanges.");
            if (!UtilityEditor.Unlocked(em, type.Kind)) return Translations.Mark("Not unlocked yet in this scenario.");
            return UtilityEditor.GameYear(em) is int year && !UtilityCatalog.Available(type, year) ? UtilityEditor.NotInService : null;
        }

        /// <summary>Why an operator may not place this here, or null. The command and the tool's preview use it.</summary>
        public static string CheckFacility(EntityManager em, FacilityType type, float3 position)
        {
            if (TypeRefusal(em, type) is string refused) return refused;

            if (Core.Terrain.MapSession.HasMap &&
                Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(Core.Terrain.MapSession.Current, position.xz, Core.Terrain.Layers.ProtectedBuilding.Utility, false) is string reserve)
            {
                return reserve;
            }

            // The ruleset's owner of the layer does not bind a private company; the ground does.
            return UtilityEditor.CheckFacility(em, type, position, editor: true);
        }

        /// <summary>Why an operator may not lay this here, or null.</summary>
        public static string CheckLine(EntityManager em, LineType type, float3 from, float3 to) =>
            TypeRefusal(em, type) ?? UtilityEditor.CheckLine(em, type, from, to, editor: true);

        // ------------------------------------------------------------ its month

        /// <summary>
        /// Operator <paramref name="operatorId"/>'s month as its network stands: its subscribers at its prices, and its
        /// masts' and cables' upkeep, site staff and electricity.
        /// </summary>
        public static TelecomOperatorMonth Month(EntityManager em, string operatorId)
        {
            var month = new TelecomOperatorMonth();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>(), ComponentType.ReadOnly<TelecomOwned>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    FacilityType type = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(e).Type.ToString());
                    if (type == null || OwnerOf(em, e) != operatorId) continue;
                    UtilityStatus.Facilities.TryGetValue(e, out FacilityStatus status);
                    UtilityMonthlyCosts cost = UtilityCosts.FacilityMonth(new FacilityRun { Type = type, PowerDrawW = status.PowerDraw, Output = status.Output, Available = status.Available });
                    month.NetworkCents += cost.TotalCents;
                    month.Masts++;
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>(), ComponentType.ReadOnly<TelecomOwned>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    UtilityLine line = em.GetComponentData<UtilityLine>(e);
                    LineType type = UtilityCatalog.Line(line.Type.ToString());
                    if (type == null || OwnerOf(em, e) != operatorId) continue;
                    month.NetworkCents += UtilityCosts.LineUpkeepCents(type, line.Length, RoadCostRules.Current);
                    month.CableMetres += line.Length;
                }
            }

            TelecomOperatorRules rules = TelecomOperatorRules.Current;
            TelecomPrices prices = TelecomOperators.Current.PricesOf(operatorId, rules);
            foreach (KeyValuePair<Entity, TelecomCustomer> c in UtilityStatus.TelecomCustomers) month.Add(c.Value, operatorId, prices, rules);
            return month;
        }

        /// <summary>
        /// Books month <paramref name="ended"/> to each telecom company that keeps books and is not settled for it yet: what
        /// its subscribers pay, and what its network and serving them cost. As the network stands when the month is settled.
        /// </summary>
        internal static void BookMonth(EntityManager em, GovernanceDefinition d, int ended)
        {
            foreach (OrganisationDefinition org in d.Organisations)
            {
                string id = OperatorOf(org);
                CompanyBook book = id == null ? null : CompanyAccounts.Current.Of(org.Id);
                if (book == null || book.SettledMonth >= ended) continue;
                TelecomOperatorMonth month = Month(em, id);
                CompanyBooks.Book(org, ended, CompanyMoney.Billing, month.BillingCents);
                CompanyBooks.Book(org, ended, CompanyMoney.Upkeep, month.CostCents(TelecomOperatorRules.Current));
            }
        }

        /// <summary>
        /// A telecom company gone insolvent: its masts and cables pass to whoever the ruleset gives their layer (the town or
        /// its region for the cables in the shipped rules), so the service goes on, and its prices are forgotten.
        /// </summary>
        internal static void WindUp(EntityManager em, OrganisationDefinition org)
        {
            var gone = new List<Entity>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<TelecomOwned>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (org.OwnsKey(Owners.TelecomOperator(OwnerOf(em, e)))) gone.Add(e);
                }
            }

            foreach (Entity e in gone) em.RemoveComponent<TelecomOwned>(e);
            string id = OperatorOf(org);
            if (id != null) TelecomOperators.Current.Forget(id);
            if (gone.Count > 0) UtilityEditor.Bump(em); // solve again: its customers are the town's now
        }
    }
}
