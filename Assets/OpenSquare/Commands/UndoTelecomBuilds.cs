using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Undo of what a private telecom operator built (issue #1412): the mast or
    /// cable built then where it stands, its price back in the company's cash.
    /// Only the operator that still owns it takes it back.
    /// </summary>
    abstract class TelecomUndo : IUndoKind, IOwnedUndoKind
    {
        public abstract UndoKind Kind { get; }

        public abstract UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now);

        protected abstract ComponentType Component { get; }

        /// <summary>Whether <paramref name="e"/> stands where the undo says.</summary>
        protected abstract bool StandsAt(EntityManager em, Entity e, float3[] points);

        protected abstract bool TakeOut(EntityManager em, Entity e);

        protected UndoEntry<UndoBuildCommand> Entry(float3[] points, long cents, long builtMs, ulong builtTick, double now) =>
            points.Length == 0 ? null : new UndoEntry<UndoBuildCommand>(Kind, 1, now, cents, UndoBuildCommand.ForPlaces(Kind, builtMs, builtTick, points));

        Entity Find(EntityManager em, UndoBuildCommand undo, out NetworkBuilt built)
        {
            built = NetworkBuilt.Unknown;
            if (undo.Points == null) return Entity.Null;
            using EntityQuery query = em.CreateEntityQuery(Component, ComponentType.ReadOnly<NetworkBuilt>(), ComponentType.ReadOnly<TelecomOwned>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (NetworkUndo.BuiltThen(em, e, undo, out NetworkBuilt b) && StandsAt(em, e, undo.Points))
                {
                    built = b;
                    return e;
                }
            }

            return Entity.Null;
        }

        public IReadOnlyList<string> OwnersIn(UndoBuildCommand undo, EntityManager em)
        {
            string owner = TelecomCompanies.OwnerOf(em, Find(em, undo, out _));
            return owner == null ? Array.Empty<string>() : CommandOwners.TelecomOperator(owner);
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            yield return Permissions.UtilitiesRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            Entity e = Find(em, undo, out NetworkBuilt built);
            OrganisationDefinition org = TelecomCompanies.CompanyOf(TelecomCompanies.OwnerOf(em, e));
            if (e == Entity.Null || !TakeOut(em, e)) return default;
            long refund = BuildRecords.Refund(built.PaidCents, undo.Editor);
            if (org == null) return new UndoOutcome(1, 0);
            CompanyAccounts.Current.Refund(org.Id, CompanyBooks.Month(em), CompanyMoney.Works, refund);
            return new UndoOutcome(1, refund);
        }
    }

    /// <summary>Undo of a telecom company's mast (<see cref="PlaceTelecomFacilityCommand"/>).</summary>
    sealed class TelecomMastUndo : TelecomUndo
    {
        public override UndoKind Kind => UndoKind.TelecomMast;

        protected override ComponentType Component => ComponentType.ReadOnly<UtilityFacility>();

        public override UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is PlaceTelecomFacilityCommand mast ? Entry(mast.UndoPoints, mast.CostCents, builtMs, builtTick, now) : null;

        protected override bool StandsAt(EntityManager em, Entity e, float3[] points)
        {
            float3 at = em.GetComponentData<UtilityFacility>(e).Position;
            return points.Length == 1 && BuildRecords.Near(at.x, at.z, points[0].x, points[0].z);
        }

        protected override bool TakeOut(EntityManager em, Entity e)
        {
            float3 at = em.GetComponentData<UtilityFacility>(e).Position;
            return UtilityEditor.FindFacility(em, at, 0f) == e && UtilityEditor.Remove(em, at, 0f, takeStateLines: false, takeCompanyLines: false) != null;
        }
    }

    /// <summary>Undo of a telecom company's fibre cable (<see cref="BuildTelecomLineCommand"/>).</summary>
    sealed class TelecomCableUndo : TelecomUndo
    {
        public override UndoKind Kind => UndoKind.TelecomCable;

        protected override ComponentType Component => ComponentType.ReadOnly<UtilityLine>();

        public override UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is BuildTelecomLineCommand cable ? Entry(cable.UndoPoints, cable.CostCents, builtMs, builtTick, now) : null;

        protected override bool StandsAt(EntityManager em, Entity e, float3[] points)
        {
            UtilityLine l = em.GetComponentData<UtilityLine>(e);
            if (points.Length != 2 || !em.Exists(l.A) || !em.Exists(l.B)) return false;
            float3 a = em.GetComponentData<UtilityPoint>(l.A).Position, b = em.GetComponentData<UtilityPoint>(l.B).Position;
            return BuildRecords.SameEnds(a.x, a.z, b.x, b.z, points[0].x, points[0].z, points[1].x, points[1].z);
        }

        protected override bool TakeOut(EntityManager em, Entity e) => UtilityEditor.RemoveLine(em, e);
    }
}
