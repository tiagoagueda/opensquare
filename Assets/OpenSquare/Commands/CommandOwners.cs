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

        /// <summary>The operators owning fleet vehicles of type <paramref name="typeId"/>, distinct and sorted.</summary>
        public static IReadOnlyList<string> VehiclesOfType(EntityManager em, string typeId)
        {
            TransitFleet fleet = TransportSystem.Of(em.World)?.Fleet;
            if (fleet == null || typeId == null)
            {
                return s_None;
            }

            var owners = new SortedSet<string>(StringComparer.Ordinal);
            foreach (FleetVehicle v in fleet.Vehicles)
            {
                if (v.TypeId == typeId) owners.Add(Owners.TransitOperator(v.OperatorId ?? TransitOperator.MunicipalId));
            }

            return new List<string>(owners);
        }

        /// <summary>The concessionaire of utility layer <paramref name="layer"/> while one runs it, else none (the town's).</summary>
        public static IReadOnlyList<string> UtilityLayer(EntityManager em, Core.Utilities.UtilityLayer layer) =>
            UtilityEditor.OperatorOf(em, layer) == UtilityOperator.Concession ? new[] { Owners.UtilityConcession(LayerKey(layer)) } : s_None;

        /// <summary>The concessionaire of what a removal at <paramref name="point"/> takes (the facility there, else the line nearest), while one runs its layer.</summary>
        public static IReadOnlyList<string> UtilityAt(EntityManager em, Unity.Mathematics.float3 point, float radius)
        {
            Entity facility = UtilityEditor.FindFacility(em, point, radius);
            if (facility != Entity.Null)
            {
                FacilityType type = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(facility).Type.ToString());
                return type == null ? s_None : UtilityLayer(em, type.Layer);
            }

            Entity line = UtilityEditor.FindLine(em, point, radius);
            LineType lineType = line == Entity.Null ? null : UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString());
            return lineType == null ? s_None : UtilityLayer(em, lineType.Layer);
        }

        /// <summary>A utility layer as owner keys name it: its name in snake_case (<c>water</c>).</summary>
        public static string LayerKey(Core.Utilities.UtilityLayer layer) => DataTable.SnakeCase(layer.ToString());
    }
}
