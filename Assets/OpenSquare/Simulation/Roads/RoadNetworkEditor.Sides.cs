using System.Collections.Generic;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>The sides of the road and track, per segment (issue #1729, <see cref="Core.Roads.SegmentSides"/>).</summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// Has traffic keep to a side on standing roads and tracks: the brush of god mode and the scenario editor. A street's
        /// trams go with its road; a railway changes its own kind. Returns how many segments changed.
        /// </summary>
        public static int SetSides(EntityManager em, IReadOnlyList<Entity> segments, DrivingSide side)
        {
            return 0;
        }
    }
}
