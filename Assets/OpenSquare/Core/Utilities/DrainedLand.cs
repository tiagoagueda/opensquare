using System.Collections.Generic;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// The rain storm drains and combined sewers took off the land of each
    /// river stretch in a solve (issue #1814), so the river model does not run
    /// it off a second time.
    /// </summary>
    public sealed class DrainedLand
    {
        /// <summary>By stretch (its index in the river flow), millilitres per second.</summary>
        public readonly Dictionary<int, long> MlPerS = new Dictionary<int, long>();

        /// <summary>Keeps rain a drain took at a point as taken off the land of the stretch it would have run to.</summary>
        public void Add(RiverFlow rivers, float x, float z, long mlPerS)
        {
            int reach = rivers == null || mlPerS <= 0 ? -1 : rivers.DrainsTo(x, z);
            if (reach < 0) return;
            MlPerS.TryGetValue(reach, out long had);
            MlPerS[reach] = had + mlPerS;
        }
    }
}
