using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>What the commands of a private company with direct-current links share (issue #1756).</summary>
    static class PowerLinkWorks
    {
        /// <summary>The company of <c>power_link:</c><paramref name="id"/>, or null with why it cannot act.</summary>
        public static OrganisationDefinition Company(string id, out string reason)
        {
            OrganisationDefinition org = PowerLinkCompanies.CompanyOf(id);
            // TRANSLATORS: Why an order to a private company that runs direct-current power links does nothing
            reason = org == null ? Translations.Mark("There is no such link company here.") : CompanyBooks.OutRefusal(org);
            return org;
        }
    }

    /// <summary>
    /// A private company (issue #1756) builds a converter station out of its own cash, or has its cable leave the map for one
    /// outside it, which the operator there builds. The station is its own. The ruleset's owner of the national grid does
    /// not matter: it is a company, not the town.
    /// </summary>
    public sealed class PlacePowerLinkStationCommand : ISimCommand, IOwnedCommand
    {
        /// <summary>The company's id, as after <c>power_link:</c>.</summary>
        public readonly string Operator;
        public readonly string Type;
        public readonly float3 Position;
        public readonly float Yaw;

        public Entity Placed { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What the company paid, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>Where the station stands as placed, for undo; empty for a landing, which is not the company's.</summary>
        public float3[] UndoPoints { get; private set; } = Array.Empty<float3>();

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.PowerLink(Operator);

        public PlacePowerLinkStationCommand(string operatorId, string type, float3 position, float yaw = 0f)
        {
            Operator = operatorId;
            Type = type;
            Position = position;
            Yaw = yaw;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            OrganisationDefinition org = PowerLinkWorks.Company(Operator, out string reason);
            FacilityType type = UtilityCatalog.Facility(Type);
            Reason = reason ?? PowerLinkCompanies.CheckFacility(entityManager, type, Position) ?? CompanyBooks.CannotAfford(org, type.CostCents);
            if (Reason != null) return;

            Core.Forestry.ForestStands.Felling wood = Simulation.Zoning.WoodlandWorks.OfUtility(type, Position.xz, Yaw); // #1823
            Placed = UtilityEditor.PlaceFacility(entityManager, type, Position, Yaw, editor: true, 0, out reason, out long cost);
            Reason = reason;
            if (Placed == Entity.Null) return;

            // The company has its own permit and the timber, as a concessionaire; left standing, the wood would be billed to the city.
            Simulation.Zoning.WoodlandWorks.Fell(wood, citySells: false);
            CostCents = cost;
            TelecomWorks.Pay(entityManager, org, Placed, cost);
            if (PowerLinkCompanies.IsLanding(type)) return;
            PowerLinkCompanies.Give(entityManager, Placed, Operator);
            UndoPoints = new[] { entityManager.GetComponentData<UtilityFacility>(Placed).Position };
        }
    }

    /// <summary>A private company (issue #1756) lays a direct-current cable of its own, out of its own cash.</summary>
    public sealed class BuildPowerLinkCableCommand : ISimCommand, IOwnedCommand
    {
        public readonly string Operator;
        public readonly string Type;
        public readonly float3 From;
        public readonly float3 To;

        public Entity Built { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What the company paid, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>The cable's two ends as laid, for undo; empty when nothing was.</summary>
        public float3[] UndoPoints { get; private set; } = Array.Empty<float3>();

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.PowerLink(Operator);

        public BuildPowerLinkCableCommand(string operatorId, string type, float3 from, float3 to)
        {
            Operator = operatorId;
            Type = type;
            From = from;
            To = to;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            OrganisationDefinition org = PowerLinkWorks.Company(Operator, out string reason);
            LineType type = UtilityCatalog.Line(Type);
            Reason = reason ?? PowerLinkCompanies.CheckLine(entityManager, type, From, To) ??
                CompanyBooks.CannotAfford(org, UtilityEditor.LineCostCents(type, From, To));
            if (Reason != null) return;

            Built = UtilityEditor.BuildLine(entityManager, type, From, To, editor: true, out reason, out long cost);
            Reason = reason;
            if (Built == Entity.Null) return;

            CostCents = cost;
            PowerLinkCompanies.Give(entityManager, Built, Operator);
            TelecomWorks.Pay(entityManager, org, Built, cost);
            UtilityLine line = entityManager.GetComponentData<UtilityLine>(Built);
            UndoPoints = new[] { entityManager.GetComponentData<UtilityPoint>(line.A).Position, entityManager.GetComponentData<UtilityPoint>(line.B).Position };
        }
    }

    /// <summary>
    /// Gives the direct-current link of the converter station at a point (both stations in the map and the cables drawn
    /// between them) to a private company, or back to the national grid's owner with an empty id (issue #1756). The state
    /// decides it (<c>state.grid</c>, held in god mode); the scenario editor and scenarios set up a map's links with it.
    /// </summary>
    public sealed class SetPowerLinkOwnerCommand : ISimCommand
    {
        public readonly float3 Point;

        /// <summary>The company's id, as after <c>power_link:</c>; empty for none.</summary>
        public readonly string Operator;

        /// <summary>The stations and cables it gave.</summary>
        public int Given { get; private set; }
        public string Reason { get; private set; }

        public SetPowerLinkOwnerCommand(float3 point, string operatorId)
        {
            Point = point;
            Operator = operatorId ?? string.Empty;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Given = 0;
            Reason = Check(entityManager, Point, Operator, out Entity station);
            if (Reason != null) return;
            foreach (Entity thing in PowerLinkCompanies.LinkOf(entityManager, station))
            {
                PowerLinkCompanies.Give(entityManager, thing, Operator);
                Given++;
            }

            UtilityEditor.Bump(entityManager);
        }

        static string Check(EntityManager em, float3 point, string id, out Entity station)
        {
            station = UtilityEditor.FindFacility(em, point, 8f);
            FacilityType type = station == Entity.Null ? null : UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(station).Type.ToString());
            // TRANSLATORS: Why a direct-current power link cannot be given to a company: no converter station stands at the place chosen
            if (type?.Role != FacilityRole.Converter) return Translations.Mark("There is no converter station there.");
            if (id.Length == 0) return null;
            // The scenario editor knows no companies: only the id's form is checked there.
            bool wellFormed = id.Length <= TelecomCompanies.MaxIdLength && id != "*" && Owners.IsWellFormed(Owners.PowerLink(id));
            if (wellFormed && Core.GameSession.IsScenarioEditor) return null;
            PowerLinkWorks.Company(wellFormed ? id : null, out string refused);
            return refused;
        }
    }
}
