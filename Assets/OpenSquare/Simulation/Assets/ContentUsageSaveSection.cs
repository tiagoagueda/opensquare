using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Assets
{
    /// <summary>
    /// How much of the city comes from each package (#410, <see cref="ModContentUsage"/>):
    /// buildings and placed assets counted by their asset's package, so the
    /// content pre-flight can tell the player what a missing package means
    /// for this city before the save loads. Information only: reading it
    /// changes nothing, and a save without it (made before version 1 of this
    /// section) opens as before, with the pre-flight's general wording.
    /// An asset whose package was already missing when the city was saved is
    /// not counted (its package cannot be told from its key). Version 2
    /// (#921) adds the keys of every asset the city has.
    /// </summary>
    [SaveSection]
    public sealed class ContentUsageSaveSection : SaveSection
    {
        public override string Id => ModContentUsage.ChunkId;
        public override int Version => ModContentUsage.Version;

        public override void Write(SaveWriter w)
        {
            var usage = new ModContentUsage();
            AssetCatalog catalog = AssetCatalog.Current;
            EntityManager em = w.EntityManager;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> buildings = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                foreach (Building b in buildings)
                {
                    usage.AddBuilding(catalog?.Find(b.AssetKey)?.Package?.Id);
                    usage.AddAsset(b.AssetKey);
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>()))
            using (NativeArray<PlacedAsset> placed = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp))
            {
                foreach (PlacedAsset p in placed)
                {
                    usage.AddPlaced(catalog?.Find(p.AssetKey)?.Package?.Id);
                    usage.AddAsset(p.AssetKey);
                }
            }

            // Version 2 (#921): the asset keys, service buildings' too, for the pre-flight's replacing packages.
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<OpenSquare.Simulation.Services.ServiceBuilding>()))
            using (NativeArray<OpenSquare.Simulation.Services.ServiceBuilding> services = q.ToComponentDataArray<OpenSquare.Simulation.Services.ServiceBuilding>(Allocator.Temp))
            {
                foreach (OpenSquare.Simulation.Services.ServiceBuilding s in services)
                {
                    usage.AddAsset(s.AssetKey);
                }
            }

            if (!usage.HasAssetKeys) usage.AddAsset(0); // a city with no assets still says so

            usage.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            try
            {
                ModContentUsage.Read(r.In, r.Version);
            }
            catch (System.Exception e) when (e is System.IO.IOException)
            {
                r.Warnings.Add("the record of content usage could not be read: " + e.Message);
            }
        }
    }
}
