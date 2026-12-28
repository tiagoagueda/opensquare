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
    /// <summary>What a private telecom operator's commands share (issue #1412): who pays, and why they are refused.</summary>
    static class TelecomWorks
    {
        /// <summary>The company of operator <paramref name="id"/>, or null with why it cannot act.</summary>
        public static OrganisationDefinition Company(string id, out string reason)
        {
            OrganisationDefinition org = TelecomCompanies.CompanyOf(id);
            reason = org == null ? Translations.Mark("There is no such telecom company here.") : CompanyBooks.OutRefusal(org);
            return org;
        }

        /// <summary>Pays <paramref name="cents"/> for works out of the company's cash and notes them on what was built, for undo.</summary>
        public static void Pay(EntityManager em, OrganisationDefinition org, Entity built, long cents)
        {
            CompanyBooks.Book(org, CompanyBooks.Month(em), CompanyMoney.Works, cents);
            NetworkBuilt.Stamp(em, built, cents);
        }
    }

    /// <summary>
    /// A private telecom operator (issue #1412) puts up a phone mast, or has a
    /// fibre exchange built where the backbone comes in, out of its own cash.
    /// The mast is its own; the exchange is part of the backbone and belongs to
    /// the backbone's owner. The ruleset's owner of the airwaves does not
    /// matter: it is a company, not the town.
    /// </summary>
    public sealed class PlaceTelecomFacilityCommand : ISimCommand, IOwnedCommand
    {
        /// <summary>The operator's id, as after <c>telecom_operator:</c>.</summary>
        public readonly string Operator;
        public readonly string Type;
        public readonly float3 Position;
        public readonly float Yaw;

        public Entity Placed { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What the company paid, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>Where a mast stands as placed, for undo; empty for an exchange, which is not the company's to take back.</summary>
        public float3[] UndoPoints { get; private set; } = Array.Empty<float3>();

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.TelecomOperator(Operator);

        public PlaceTelecomFacilityCommand(string operatorId, string type, float3 position, float yaw = 0f)
        {
            Operator = operatorId;
            Type = type;
            Position = position;
            Yaw = yaw;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            OrganisationDefinition org = TelecomWorks.Company(Operator, out string reason);
            FacilityType type = UtilityCatalog.Facility(Type);
            Reason = reason ?? TelecomCompanies.CheckFacility(entityManager, type, Position) ?? CompanyBooks.CannotAfford(org, type.CostCents);
            if (Reason != null) return;

            Placed = UtilityEditor.PlaceFacility(entityManager, type, Position, Yaw, editor: true, 0, out reason, out long cost);
            Reason = reason;
            if (Placed == Entity.Null) return;

            CostCents = cost;
            TelecomWorks.Pay(entityManager, org, Placed, cost);
            if (TelecomCompanies.IsExchange(type)) return;
            TelecomCompanies.Give(entityManager, Placed, Operator);
            UndoPoints = new[] { entityManager.GetComponentData<UtilityFacility>(Placed).Position };
        }
    }

    /// <summary>
    /// A private telecom operator (issue #1412) lays a fibre cable of its own,
    /// out of its own cash. It joins the cables and exchanges it touches,
    /// whoever has them: networks interconnect. Buildings along it take their
    /// line from the cable nearest them.
    /// </summary>
    public sealed class BuildTelecomLineCommand : ISimCommand, IOwnedCommand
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

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.TelecomOperator(Operator);

        public BuildTelecomLineCommand(string operatorId, string type, float3 from, float3 to)
        {
            Operator = operatorId;
            Type = type;
            From = from;
            To = to;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            OrganisationDefinition org = TelecomWorks.Company(Operator, out string reason);
            LineType type = UtilityCatalog.Line(Type);
            Reason = reason ?? TelecomCompanies.CheckLine(entityManager, type, From, To) ??
                CompanyBooks.CannotAfford(org, UtilityEditor.LineCostCents(type, From, To));
            if (Reason != null) return;

            Built = UtilityEditor.BuildLine(entityManager, type, From, To, editor: true, out reason, out long cost);
            Reason = reason;
            if (Built == Entity.Null) return;

            CostCents = cost;
            TelecomCompanies.Give(entityManager, Built, Operator);
            TelecomWorks.Pay(entityManager, org, Built, cost);
            UtilityLine line = entityManager.GetComponentData<UtilityLine>(Built);
            UndoPoints = new[] { entityManager.GetComponentData<UtilityPoint>(line.A).Position, entityManager.GetComponentData<UtilityPoint>(line.B).Position };
        }
    }

    /// <summary>A private telecom operator (issue #1412) sets what its subscribers pay a month, within what the ruleset allows.</summary>
    public sealed class SetTelecomPricesCommand : ISimCommand, IOwnedCommand
    {
        public readonly string Operator;
        public readonly long FibreCents;
        public readonly long MobileCents;

        public string Reason { get; private set; }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.TelecomOperator(Operator);

        public SetTelecomPricesCommand(string operatorId, TelecomPrices prices)
        {
            Operator = operatorId;
            FibreCents = prices.FibreCents;
            MobileCents = prices.MobileCents;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TelecomWorks.Company(Operator, out string reason);
            var prices = new TelecomPrices(FibreCents, MobileCents);
            Reason = reason ?? (TelecomOperators.Allowed(prices, TelecomOperatorRules.Current) ? null : Translations.Mark("The rules do not allow that price."));
            if (Reason == null) TelecomOperators.Current.SetPrices(Operator, prices);
        }
    }
}
