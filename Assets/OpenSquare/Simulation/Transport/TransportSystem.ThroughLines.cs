using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Lines with both ends beyond the map (issue #1414, <see cref="ThroughLines"/>) as the service runs them: the railway end
    /// each comes in by, resolved as its far one is, and for goods trains the train. A passenger line's trains are bought and
    /// kept like any line's; a goods line's are its railway's, beyond the map, and not in the town's fleet.
    /// </summary>
    public sealed partial class TransportSystem
    {
        /// <summary>Gives a line's input its near end: with that railway gone, or both ends now the same, the line is suspended like one whose far end is.</summary>
        static void ComesInFromBeyond(EntityManager em, Entity e, BusLine line, BusLineInput input, List<(long id, float x, float z)> ends)
        {
            float2? edge = TransportEditor.NearestMapEdge(ends, line.NearAt);
            float2 at = edge ?? line.NearAt;
            input.Near = (CoachLinks.NearEdgeKey(line.Number), at);
            input.NearKm = line.NearKm;
            input.Depot = (input.Near.Value.key, at);
            float2 far = input.Outside.Value.at;
            input.OutsideGone |= !edge.HasValue || ThroughLines.SameEnd(at.x, at.y, far.x, far.y);
            if (TransitSystems.Of(line.Mode).Freight) input.VehicleType = YardTrain(em, e).Id;
        }

        /// <summary>The gauge and power of the railway at a point (<see cref="TrackNear"/>): unwired main line while the traffic has no lanes yet.</summary>
        public static YardTrack TrackAtPoint(TrafficSim sim, float2 at) =>
            sim?.Network == null ? YardTrack.Unwired(Core.Rail.RailRules.Current) : TrackNear(sim.Network, at);

        /// <summary>Whether an input is a goods line through the map: its trains are no fleet of the town's.</summary>
        static bool IsThroughFreight(BusLineInput input) =>
            input.Near.HasValue && TransitVehicleCatalog.Type(input.VehicleType) is TransitVehicleType type && TransitSystems.Of(type.Mode).Freight;
    }
}
