using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>The ground of the terminals no wild tree is drawn on (#1749).</summary>
    public static partial class FreightQueries
    {
        /// <summary>
        /// Clears the ground of every loading place, store, gate, other part and hump tower of the terminals, <paramref name="margin"/>
        /// metres round each. Only the drawing, as under buildings and at airports: the stands of trees are not felled.
        /// </summary>
        public static void Clear(EntityManager em, GroundClearing into, float margin)
        {
            // A hump's tower is no part of a terminal: it stands wherever the track has that role.
            foreach (Entity track in All<FreightTrack>(em))
            {
                if (!TryTower(em, track, out float2 at, out float yaw)) continue;
                float turned = math.radians(yaw);
                into.AddRect(at.x, at.y, FreightPartModels.HumpTower.Length * 0.5f + margin, FreightPartModels.HumpTower.Width * 0.5f + margin, math.sin(turned), math.cos(turned));
            }

            if (!Any(em)) return;
            var ground = new List<Rect2>();
            Footprints<LoadingPlace>(em, ground);
            Footprints<FreightStorage>(em, ground);
            Footprints<TerminalPart>(em, ground);
            foreach (Rect2 r in ground)
            {
                if (r.HalfSize.x > 0f && r.HalfSize.y > 0f) into.AddRect(r.Centre.x, r.Centre.y, r.HalfSize.y + margin, r.HalfSize.x + margin, r.Forward.x, r.Forward.y);
            }
        }

        static void Footprints<T>(EntityManager em, List<Rect2> into) where T : unmanaged, IComponentData
        {
            foreach (Entity e in All<T>(em)) Footprint(em, e, into);
        }
    }
}
