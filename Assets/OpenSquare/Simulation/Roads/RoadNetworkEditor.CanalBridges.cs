using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    public static partial class RoadNetworkEditor
    {
        /// <summary>What a straight canal bridge (<c>CanalBridgeLines</c>, #1765) passes over, as a road's bridge has it.</summary>
        internal static List<BridgeObstacle> CanalBridgeObstacles(EntityManager em, BridgePath path, float halfWidth) =>
            Obstacles(em, Bezier3.Line(path.Points[0], path.Points[path.Points.Length - 1]), path, halfWidth, Entity.Null);

        /// <summary>The first thing to tell the player of a canal bridge that cannot be.</summary>
        internal static BridgeIssue CanalBridgeIssue(BridgeDesign design) => Worst(design);
    }
}
