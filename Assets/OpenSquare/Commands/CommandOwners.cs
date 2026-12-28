using System;
using System.Collections.Generic;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The owners of what commands touch (<see cref="IOwnedCommand"/>, issue
    /// #1410): a line's and a fleet vehicle's transit operator, a utility
    /// layer's concessionaire while it runs the layer. Owner keys are
    /// <see cref="Owners"/>'; a governance file's organisations own them.
    /// </summary>
    public static class CommandOwners
    {
        static readonly string[] s_None = Array.Empty<string>();

        /// <summary>The operator of line <paramref name="number"/> (bus, tram, metro, train), or none when there is no such line.</summary>
        public static IReadOnlyList<string> Line(EntityManager em, int number)
        {
            Entity e = TransportEditor.FindLine(em, number);
            return e == Entity.Null ? s_None : new[] { Owners.TransitOperator(em.GetComponentData<BusLine>(e).OperatorId) };
        }

        /// <summary>
        /// The owner of line <paramref name="number"/>'s route: its stops, its shape, its way out of the map and whether it
        /// runs at all. Its operator, but for a concession (issue #1412): there the route is what the town contracted for,
        /// so it names no owner and stays the town's to change.
        /// </summary>
        public static IReadOnlyList<string> Route(EntityManager em, int number)
        {
            Entity e = TransportEditor.FindLine(em, number);
            if (e == Entity.Null) return s_None;
            string operatorId = em.GetComponentData<BusLine>(e).OperatorId;
            return TransitRules.Current.Operator(operatorId)?.Kind == OperatorKind.Concession ? s_None : new[] { Owners.TransitOperator(operatorId) };
        }

        /// <summary>The transit operator that owns the facility at a point (issue #1414, <see cref="InfrastructureOwners"/>), or none: the town's.</summary>
        public static IReadOnlyList<string> Facility(EntityManager em, Unity.Mathematics.float3 point, float radius) =>
            Infrastructure(em, TransportEditor.FindFacility(em, point, radius));

        /// <summary>The transit operator that owns a facility or a railway tunnel's segment (issue #1414), or none.</summary>
        public static IReadOnlyList<string> Infrastructure(EntityManager em, Entity thing) =>
            InfrastructureOwners.OwnerOf(em, thing) is string id ? new[] { Owners.TransitOperator(id) } : s_None;

        /// <summary>Transit operator <paramref name="operatorId"/> (null: the municipal company, as a purchase defaults to).</summary>
        public static IReadOnlyList<string> Operator(string operatorId) =>
            new[] { Owners.TransitOperator(string.IsNullOrEmpty(operatorId) ? TransitOperator.MunicipalId : operatorId) };

        /// <summary>The operators of fleet vehicles <paramref name="fleetNumbers"/>, distinct and sorted.</summary>
        public static IReadOnlyList<string> Vehicles(EntityManager em, IEnumerable<int> fleetNumbers)
        {
            TransitFleet fleet = TransportSystem.Of(em.World)?.Fleet;
            if (fleet == null || fleetNumbers == null)
            {
                return s_None;
            }

            var owners = new SortedSet<string>(StringComparer.Ordinal);
            foreach (int id in fleetNumbers)
            {
                FleetVehicle v = fleet.Find(id);
                if (v != null) owners.Add(Owners.TransitOperator(v.OperatorId ?? TransitOperator.MunicipalId));
            }

            return new List<string>(owners);
        }

        /// <summary>The concessionaire of utility layer <paramref name="layer"/> while one runs it, else none (the town's).</summary>
        public static IReadOnlyList<string> UtilityLayer(EntityManager em, Core.Utilities.UtilityLayer layer) =>
            UtilityEditor.OperatorOf(em, layer) == UtilityOperator.Concession ? new[] { Owners.UtilityConcession(LayerKey(layer)) } : s_None;

        /// <summary>
        /// Whoever may hold the concession of utility layer <paramref name="layer"/>, whether or not one runs it now: what a
        /// company decides about a layer (its bids, its contract) is its own (issue #1412).
        /// </summary>
        public static IReadOnlyList<string> UtilityConcessionaire(Core.Utilities.UtilityLayer layer) => new[] { Owners.UtilityConcession(LayerKey(layer)) };

        /// <summary>Private telecom operator <paramref name="operatorId"/> (issue #1412).</summary>
        public static IReadOnlyList<string> TelecomOperator(string operatorId) => new[] { Owners.TelecomOperator(operatorId) };

        /// <summary>The direct-current links of company <paramref name="id"/> (issue #1756).</summary>
        public static IReadOnlyList<string> PowerLink(string id) => new[] { Owners.PowerLink(id) };

        /// <summary>The company that owns, or else the concessionaire of what a removal at <paramref name="point"/> takes (the facility there, else the line nearest), while one runs its layer.</summary>
        public static IReadOnlyList<string> UtilityAt(EntityManager em, Unity.Mathematics.float3 point, float radius)
        {
            Entity facility = UtilityEditor.FindFacility(em, point, radius);
            if (facility != Entity.Null)
            {
                // A project concession's facility comes down only with its contract bought back, which the town pays: the town's to decide (#1412).
                if (ConcessionContracts.TryGetProject(em, Core.Saving.PersistentIds.Of(em, facility), out _)) return s_None;
                if (CompanyUtilities.OwnerKeyOf(em, facility) is string company) return new[] { company };
                FacilityType type = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(facility).Type.ToString());
                return type == null ? s_None : UtilityLayer(em, type.Layer);
            }

            Entity line = UtilityEditor.FindLine(em, point, radius);
            if (CompanyUtilities.OwnerKeyOf(em, line) is string cable) return new[] { cable };
            LineType lineType = line == Entity.Null ? null : UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString());
            return lineType == null ? s_None : UtilityLayer(em, lineType.Layer);
        }

        /// <summary>A utility layer as owner keys name it: its name in snake_case (<c>water</c>).</summary>
        public static string LayerKey(Core.Utilities.UtilityLayer layer) => DataTable.SnakeCase(layer.ToString());
    }
}
