using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Surfaces;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What the lane network and the traffic read of the paint on roads (issue #1406).</summary>
    public static class RoadPaintRules
    {
        /// <summary>The surface layer's version; 0 before anything is painted.</summary>
        public static uint Version(EntityManager em) => SurfaceLayerState.Find(em)?.Version ?? 0u;

        /// <summary>Names the hatched islands over junctions as they lie; 0 for none.</summary>
        public static ulong HatchStamp(EntityManager em)
        {
            SurfaceLayer layer = SurfaceLayerState.Find(em);
            if (layer == null || layer.Anchored == 0) return 0;
            ulong stamp = 0;
            foreach (SurfaceItem item in layer.Items)
            {
                if (item.Kind != SurfaceKind.Hatching || item.Anchor.Kind != SurfaceAnchorKind.Node) continue;
                stamp = unchecked((stamp ^ item.Id) * 1099511628211UL + item.Anchor.Target + 1UL);
                foreach (float2 p in item.World) stamp = unchecked((stamp ^ ((ulong)math.asuint(p.x) << 32 | math.asuint(p.y))) * 1099511628211UL);
            }

            return stamp;
        }

        /// <summary>Whether the junctions have the islands the lane network was built with. Looked at only when something was painted.</summary>
        internal static bool SameHatching(EntityManager em, LaneNetworkSingleton current)
        {
            uint version = Version(em);
            if (version == current.HatchVersion) return true;
            if (HatchStamp(em) != current.HatchStamp) return false;
            current.HatchVersion = version;
            return true;
        }

        /// <summary>The hatched islands over each junction, in the order they were painted; null for none anywhere.</summary>
        internal static Dictionary<Entity, List<float2[]>> Hatched(EntityManager em)
        {
            SurfaceLayer layer = SurfaceLayerState.Find(em);
            if (layer == null || layer.Anchored == 0) return null;
            Dictionary<Entity, List<float2[]>> found = null;
            foreach (SurfaceItem item in layer.Items)
            {
                if (item.Kind != SurfaceKind.Hatching || item.Anchor.Kind != SurfaceAnchorKind.Node) continue;
                Entity node = SurfaceRoads.EntityOf(em, item.Anchor.Target);
                if (node == Entity.Null) continue;
                found ??= new Dictionary<Entity, List<float2[]>>();
                if (!found.TryGetValue(node, out List<float2[]> islands)) found[node] = islands = new List<float2[]>();
                islands.Add(item.World);
            }

            return found;
        }
    }
}
