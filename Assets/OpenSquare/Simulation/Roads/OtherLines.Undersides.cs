using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    // What raised ground may not rise into (#1765, #1808): the bridges of canals, funiculars and monorails from below.
    public static partial class OtherLines
    {
        /// <summary>
        /// The parts of canal bridges, and of funiculars and monorails where a bridge carries them, that come into a box on the
        /// map (min x, min z, max x, max z). <see cref="OtherLinePart.Below"/> is the real depth of their girders and arches.
        /// </summary>
        /// <param name="since">Only those whose persistent id is this or later; 0 for all.</param>
        public static List<OtherLinePart> BridgesNear(EntityManager em, float4 box, ulong since = 0)
        {
            var parts = new List<OtherLinePart>();
            bool Counts(Entity e) => since == 0 || PersistentIds.Of(em, e) >= since;
            foreach (Entity e in LineBridges.Lines(em))
            {
                if (!Counts(e) || !LineBridges.Has(em, e)) continue;
                if (em.HasComponent<Funicular>(e))
                {
                    Funicular line = em.GetComponentData<Funicular>(e);
                    if (line.TypeInfo is FunicularType type) AddFunicular(type, FunicularLines.Track(em, e, line), line.Bottom, line.Top, null, LineBridges.Of(em, e), box, parts);
                }
                else if (em.HasComponent<MonorailLine>(e) && MonorailCatalog.Type(em.GetComponentData<MonorailLine>(e).TypeId) is MonorailType type)
                {
                    AddMonorail(type, MonorailEditor.Supports(em, e), null, LineBridges.Of(em, e), box, parts);
                }
            }

            parts.RemoveAll(p => !p.OnBridge);
            foreach ((Entity e, CanalBridge _) in CanalBridgeLines.All(em))
            {
                if (Counts(e) && CanalBridgeLines.Shape(em, e) is CanalBridgeShape s) parts.AddRange(s.Parts());
            }

            parts.RemoveAll(p => math.max(p.A.x, p.B.x) + p.Half < box.x || math.min(p.A.x, p.B.x) - p.Half > box.z ||
                                 math.max(p.A.z, p.B.z) + p.Half < box.y || math.min(p.A.z, p.B.z) - p.Half > box.w);
            return parts;
        }
    }
}
