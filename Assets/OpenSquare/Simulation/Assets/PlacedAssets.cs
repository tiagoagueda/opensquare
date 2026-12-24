using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Saving;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Assets
{
    /// <summary>
    /// A package asset the player placed by hand: a tree, a bench, a lamp, a
    /// bus shelter. It stands on the ground wherever the ground is (the
    /// terrain can change under it), its front (+Z of the model) turned
    /// <see cref="Yaw"/> degrees clockwise from north (+Z). Part of the save.
    /// </summary>
    public struct PlacedAsset : IComponentData
    {
        /// <summary>Never reused, so commands and the console can name it.</summary>
        public int Id;

        /// <summary><see cref="AssetCatalog.KeyOf"/> of the asset's full id.</summary>
        public uint AssetKey;

        /// <summary>Map position (x, z), centimetre precision.</summary>
        public float2 Position;

        /// <summary>Degrees clockwise from north, to a hundredth of a degree (PlacementSnap), 0 to 360.</summary>
        public float Yaw;

        /// <summary>
        /// A real map's projection at its place, for a located asset the map
        /// placed (issue #951): <see cref="PlacementFrame"/>'s Dxx, Dxz, Dzx
        /// and Dzz; all 0 (none) for everything else. Its model, lights,
        /// clearance and decks are drawn and built through it.
        /// </summary>
        public float4 Frame;

        /// <summary><see cref="Frame"/> as the frame it stands for.</summary>
        public PlacementFrame MapFrame => new PlacementFrame(Frame.x, Frame.y, Frame.z, Frame.w);

        /// <summary>
        /// Its size against its model's, to a hundredth: a painted tree 15 %
        /// smaller or larger (issue #698, <see cref="ForestBrush.MinSize"/> to
        /// <see cref="ForestBrush.MaxSize"/>); 0 (as in a save from before) and
        /// 1 both mean the model's own size. Read it through <see cref="SizeFactor"/>.
        /// </summary>
        public float Size;

        /// <summary><see cref="Size"/>, 1 when it has none.</summary>
        public float SizeFactor => Size > 0f ? Size : 1f;
    }

    /// <summary>Singleton: <see cref="Version"/> changes whenever a placed asset is added or removed.</summary>
    public struct PlacedAssetRegistry : IComponentData
    {
        public uint Version;
        public int NextId;
    }

    /// <summary>Adds and removes placed assets. Only commands call these.</summary>
    public static class PlacedAssets
    {
        /// <summary>Positions are kept to the centimetre and headings to a hundredth of a degree (<see cref="PlacementSnap"/>), so every machine stores the same numbers.</summary>
        public static float2 Snap(float2 p) => math.round(p * 100f) / 100f;

        public static float SnapYaw(float yaw) => PlacementSnap.Yaw(yaw);

        /// <summary>A size as <see cref="PlacedAsset.Size"/> keeps it: to a hundredth, within 15 % of the model's (<see cref="ForestBrush.SnapSize"/>).</summary>
        public static float SnapSize(float size) => ForestBrush.SnapSize(size);

        /// <summary>A frame as <see cref="PlacedAsset.Frame"/> keeps it; none when it is not plausible.</summary>
        public static float4 FrameOf(PlacementFrame frame) => frame.IsPlausible ? new float4(frame.Dxx, frame.Dxz, frame.Dzx, frame.Dzz) : float4.zero;

        public static uint Version(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAssetRegistry));
            return q.TryGetSingleton(out PlacedAssetRegistry r) ? r.Version : 0u;
        }

        static Entity Registry(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAssetRegistry));
            if (q.TryGetSingletonEntity<PlacedAssetRegistry>(out Entity e)) return e;
            e = em.CreateEntity(typeof(PlacedAssetRegistry));
            em.SetName(e, "PlacedAssetRegistry");
            em.SetComponentData(e, new PlacedAssetRegistry { NextId = 1 });
            return e;
        }

        static void Bump(EntityManager em, int newIds = 0)
        {
            Entity e = Registry(em);
            PlacedAssetRegistry r = em.GetComponentData<PlacedAssetRegistry>(e);
            r.Version++;
            if (r.NextId <= 0) r.NextId = 1;
            r.NextId += newIds;
            em.SetComponentData(e, r);
        }

        /// <summary>Places one asset; returns its id.</summary>
        public static int Place(EntityManager em, uint assetKey, float2 position, float yaw) => Place(em, assetKey, position, yaw, PlacementFrame.Identity);

        /// <summary>Places one asset through a real map's projection at its place (issue #951); returns its id.</summary>
        public static int Place(EntityManager em, uint assetKey, float2 position, float yaw, PlacementFrame frame) => Place(em, assetKey, position, yaw, frame, 1f);

        /// <summary>Places one asset through a frame (none: <see cref="PlacementFrame.Identity"/>) at a size against its model's (issue #698, <see cref="SnapSize"/>); returns its id.</summary>
        public static int Place(EntityManager em, uint assetKey, float2 position, float yaw, PlacementFrame frame, float size)
        {
            Entity reg = Registry(em);
            int id = math.max(1, em.GetComponentData<PlacedAssetRegistry>(reg).NextId);
            Entity e = em.CreateEntity(typeof(PlacedAsset));
            em.SetComponentData(e, new PlacedAsset { Id = id, AssetKey = assetKey, Position = Snap(position), Yaw = SnapYaw(yaw), Frame = FrameOf(frame), Size = SnapSize(size) });
            PlacedAssetRegistry r = em.GetComponentData<PlacedAssetRegistry>(reg);
            r.NextId = id + 1;
            r.Version++;
            em.SetComponentData(reg, r);
            return id;
        }

        /// <summary>
        /// Removes placed assets whose position is within <paramref name="radius"/> of a point; returns how many. It
        /// does not ask whether one is a unit of a placed blueprint (<see cref="PlacedBlueprints"/>): commands do.
        /// </summary>
        public static int RemoveNear(EntityManager em, float2 centre, float radius)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAsset));
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PlacedAsset> all = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            int removed = 0;
            var ids = new HashSet<int>();
            for (int i = 0; i < all.Length; i++)
            {
                if (math.distancesq(all[i].Position, centre) <= radius * radius)
                {
                    ids.Add(all[i].Id);
                    em.DestroyEntity(entities[i]);
                    removed++;
                }
            }

            // A structure's decks go with it (issue #591), as a demolished road or railway.
            Simulation.Roads.RoadNetworkEditor.RemoveLandmarkDecks(em, ids);
            PlacedBlueprints.Forget(em, ids); // a record never names what no longer stands (#1623)
            if (removed > 0) Bump(em);
            return removed;
        }

        /// <summary>Removes the placed assets with these ids, and their decks (undo, issue #484); returns how many.</summary>
        public static int Remove(EntityManager em, ICollection<int> ids)
        {
            if (ids == null || ids.Count == 0) return 0;
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAsset));
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PlacedAsset> all = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            var removed = new HashSet<int>();
            for (int i = 0; i < all.Length; i++)
            {
                if (!ids.Contains(all[i].Id)) continue;
                removed.Add(all[i].Id);
                em.DestroyEntity(entities[i]);
            }

            Simulation.Roads.RoadNetworkEditor.RemoveLandmarkDecks(em, removed);
            PlacedBlueprints.Forget(em, removed); // #1623
            if (removed.Count > 0) Bump(em);
            return removed.Count;
        }

        /// <summary>
        /// Puts another asset in the place of the placed assets with these ids
        /// (issue #692): each keeps its id, place, heading and size. Only for
        /// assets without decks, which a structure would have to build again.
        /// Returns how many changed.
        /// </summary>
        public static int Swap(EntityManager em, ICollection<int> ids, uint assetKey)
        {
            if (ids == null || ids.Count == 0) return 0;
            var wanted = new HashSet<int>(ids);
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAsset));
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            int swapped = 0;
            for (int i = 0; i < entities.Length; i++)
            {
                PlacedAsset a = em.GetComponentData<PlacedAsset>(entities[i]);
                if (a.AssetKey == assetKey || !wanted.Contains(a.Id)) continue;
                a.AssetKey = assetKey;
                em.SetComponentData(entities[i], a);
                swapped++;
            }

            if (swapped > 0) Bump(em);
            return swapped;
        }

        /// <summary>
        /// Moves one placed asset (issue #591) to a new position and heading,
        /// snapped as when placed; false when there is none with that id. Its
        /// decks are the caller's to rebuild. A moved asset no longer stands at
        /// its real place: it loses its real map's frame (issue #951) and is
        /// drawn rigid.
        /// </summary>
        public static bool Move(EntityManager em, int id, float2 position, float yaw, out PlacedAsset moved)
        {
            moved = default;
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAsset));
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                PlacedAsset a = em.GetComponentData<PlacedAsset>(entities[i]);
                if (a.Id != id) continue;
                a.Position = Snap(position);
                a.Yaw = SnapYaw(yaw);
                a.Frame = float4.zero;
                em.SetComponentData(entities[i], a);
                moved = a;
                Bump(em);
                return true;
            }

            return false;
        }

        /// <summary>Removes every placed asset; returns how many.</summary>
        public static int RemoveAll(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAsset));
            int n = q.CalculateEntityCount();
            using (NativeArray<PlacedAsset> all = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp))
            {
                var ids = new HashSet<int>();
                for (int i = 0; i < all.Length; i++) ids.Add(all[i].Id);
                Simulation.Roads.RoadNetworkEditor.RemoveLandmarkDecks(em, ids); // issue #591
            }

            em.DestroyEntity(q);
            PlacedBlueprints.Clear(em); // with every asset gone, no blueprint stands (#1623)
            if (n > 0) Bump(em);
            return n;
        }

        /// <summary>Every placed asset, by id.</summary>
        public static List<PlacedAsset> All(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAsset));
            using NativeArray<PlacedAsset> all = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            var list = new List<PlacedAsset>(all.ToArray());
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }
    }

    /// <summary>
    /// Saves the placed assets: each one's asset (full id and key), position
    /// and heading, by id. An asset whose package is missing when the save
    /// is opened stays in the city, invisible, and comes back with its package.
    /// Version 2 adds each one's deck choices (#823, <see cref="PlacedDeckChoices"/>);
    /// version 3 its real map's frame (#951, <see cref="PlacedAsset.Frame"/>):
    /// a byte, 1 when it has one, then its four numbers; version 4 its size
    /// (#698, <see cref="PlacedAsset.Size"/>): a float, 1 for the model's own.
    /// </summary>
    [SaveSection]
    public sealed class PlacedAssetSaveSection : SaveSection
    {
        public override string Id => "assets.placed";
        public override int Version => 4;
        public override int Order => 120;
        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<PlacedAsset>() };

        public override void Write(SaveWriter w)
        {
            BinaryWriter o = w.Out;
            using EntityQuery reg = w.EntityManager.CreateEntityQuery(typeof(PlacedAssetRegistry));
            o.Write(reg.TryGetSingleton(out PlacedAssetRegistry r) ? r.NextId : 1);
            List<Entity> owned = w.Owned(ComponentType.ReadOnly<PlacedAsset>());
            o.Write(owned.Count);
            foreach (Entity e in owned)
            {
                PlacedAsset a = w.EntityManager.GetComponentData<PlacedAsset>(e);
                w.WriteOwned(e);
                o.Write(a.Id);
                o.Write(a.AssetKey);
                o.Write(AssetCatalog.Current.Find(a.AssetKey)?.FullId ?? string.Empty);
                o.Write(a.Position.x);
                o.Write(a.Position.y);
                o.Write(a.Yaw);
                PlacedDeckChoices.Write(o, w.EntityManager, e); // version 2 (#823)
                bool framed = !a.Frame.Equals(float4.zero); // version 3 (#951)
                o.Write((byte)(framed ? 1 : 0));
                if (framed)
                {
                    o.Write(a.Frame.x);
                    o.Write(a.Frame.y);
                    o.Write(a.Frame.z);
                    o.Write(a.Frame.w);
                }

                o.Write(a.SizeFactor); // version 4 (#698)
            }
        }

        /// <summary>A placed asset's size as version 4 wrote it, kept within 15 % of the model's (a damaged or hostile save cannot make a giant).</summary>
        public static float ReadSize(BinaryReader i) => PlacedAssets.SnapSize(i.ReadSingle());

        /// <summary>A placed asset's frame as version 3 wrote it; none when it has none, or when it is not one a real map could give (a damaged or hostile save).</summary>
        public static float4 ReadFrame(BinaryReader i)
        {
            if (i.ReadByte() == 0) return float4.zero;
            var f = new PlacementFrame(i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            return PlacedAssets.FrameOf(f);
        }

        public override void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            EntityManager em = r.EntityManager;
            int nextId = i.ReadInt32();
            int count = i.ReadInt32();
            var missing = new SortedSet<string>(System.StringComparer.Ordinal);
            for (int k = 0; k < count; k++)
            {
                Entity e = r.ReadEntity();
                // A key of a package another one replaces now names the replacement's asset (#921).
                var a = new PlacedAsset { Id = i.ReadInt32(), AssetKey = AssetCatalog.Current.Canonical(i.ReadUInt32()) };
                string fullId = i.ReadString();
                a.Position = new float2(i.ReadSingle(), i.ReadSingle());
                a.Yaw = i.ReadSingle();
                if (AssetCatalog.Current.Find(a.AssetKey) == null) missing.Add(fullId.Length > 0 ? fullId : a.AssetKey.ToString("x8"));
                if (e == Entity.Null) e = em.CreateEntity();
                if (r.Version >= 2) PlacedDeckChoices.Read(i, em, e, AssetCatalog.Current.Find(a.AssetKey)?.Definition, fullId, r.Warnings); // #823
                if (r.Version >= 3) a.Frame = ReadFrame(i); // #951
                a.Size = r.Version >= 4 ? ReadSize(i) : 1f; // #698
                em.AddComponentData(e, a);
            }

            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedAssetRegistry));
            Entity regEntity = q.TryGetSingletonEntity<PlacedAssetRegistry>(out Entity found) ? found : em.CreateEntity(typeof(PlacedAssetRegistry));
            PlacedAssetRegistry reg = em.GetComponentData<PlacedAssetRegistry>(regEntity);
            reg.NextId = nextId;
            reg.Version++;
            em.SetComponentData(regEntity, reg);
            foreach (string id in missing)
            {
                r.Warnings.Add($"placed asset '{id}' is not in the loaded packages; it stays hidden until its package is back");
            }
        }
    }
}
