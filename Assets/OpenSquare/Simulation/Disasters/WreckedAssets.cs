using System.Collections.Generic;
using OpenSquare.Simulation.Assets;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>
    /// Placed assets a disaster put out of use (#1816): until the repair is done they draw no visitors
    /// (<see cref="People.TourismSystem"/>), their shops are shut (<see cref="Zoning.FirmSiteServices"/>) and pay no
    /// rent, and no new firm moves in (<see cref="AssetCommerceUnits"/>). Nothing here is saved: it follows the damage records.
    /// </summary>
    public static class WreckedAssets
    {
        /// <summary>Rises when an asset goes out of use or is repaired, for what keeps a copy.</summary>
        public static int Revision { get; private set; }

        public static void Changed() => Revision++;

        /// <summary>The ids (<see cref="PlacedAsset.Id"/>) of the placed assets out of use; null when there are none.</summary>
        public static HashSet<int> Ids(EntityManager em)
        {
            if (!DisasterDamage.AnyCut) return null;
            HashSet<int> ids = null;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PlacedAsset> assets = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (DisasterDamage.IsCut(entities[i])) (ids ??= new HashSet<int>()).Add(assets[i].Id);
            }

            return ids;
        }
    }
}
