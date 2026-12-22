using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// An island platform's faces in the save (#1397): block <c>platforms.island</c> of each platform record in
    /// <c>transport.platforms</c> (the section keeps its version 1). Version 1: the other face (<see cref="Platform.Island"/>).
    /// Written only for an island's faces, so side platforms and old saves read as before; a face whose other face is not
    /// in the save, or that does not name it back, is read as a side platform (<see cref="IslandFaces.Other"/>). Version 2 adds a byte:
    /// how the face's track came to be where it is (<see cref="Platform.IslandMade"/>: 1 moved apart, 2 split from a double
    /// track); version 1 reads as 0 (its track is taken as it lies when the island is resized).
    /// </summary>
    [StationSaveBlock]
    public sealed class PlatformIslandBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.Platform;
        public override string Key => "platforms.island";
        public override int Version => 2;

        public override bool Has(EntityManager em, Entity entity) =>
            em.HasComponent<Platform>(entity) && em.GetComponentData<Platform>(entity).IsIsland;

        public override void Write(SaveWriter w, Entity entity)
        {
            Platform p = w.EntityManager.GetComponentData<Platform>(entity);
            w.WriteEntityOrGone(p.Island);
            w.Out.Write(p.IslandMade);
        }

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            Entity other = r.ReadEntity();
            byte made = version >= 2 ? r.In.ReadByte() : (byte)0;
            if (other == entity || !em.HasComponent<Platform>(entity)) return;
            Platform p = em.GetComponentData<Platform>(entity);
            p.Island = other;
            p.IslandMade = made;
            em.SetComponentData(entity, p);
        }
    }
}
