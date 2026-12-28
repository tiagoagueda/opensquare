using System.Collections.Generic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>Stops go over with their traffic when a street is turned to its other side (issue #1729, <see cref="SetSides(EntityManager, IReadOnlyList{Entity}, Core.Setup.DrivingSide)"/>).</summary>
    public static partial class RoadNetworkEditor
    {
        static partial void TakeStops(EntityManager em, List<Entity> segments, ref object stops) => stops = new TransportEditor.StopsOfStreets(em, segments);

        static partial void MoveStops(EntityManager em, object stops) => ((TransportEditor.StopsOfStreets)stops).MoveAcross(em);
    }
}
