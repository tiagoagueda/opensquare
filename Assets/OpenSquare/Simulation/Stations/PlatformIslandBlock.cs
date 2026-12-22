using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// An island platform's faces in the save (#1397): block <c>platforms.island</c> of each platform record in
    /// <c>transport.platforms</c> (the section keeps its version 1). Version 1: the other face (<see cref="Platform.Island"/>).
    /// Written only for an island's faces, so side platforms and old saves read as before; a face whose other face is not
    /// in the save, or that does not name it back, is read as a side platform (<see cref="IslandFaces.Other"/>).
    /// </summary>
    [StationSaveBlock]
    public sealed class PlatformIslandBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.Platform;
        public override string Key => "platforms.island";
        public override int Version => 1;

        public override bool Has(EntityManager em, Entity entity) =>
            em.HasComponent<Platform>(entity) && em.GetComponentData<Platform>(entity).IsIsland;

        public override void Write(SaveWriter w, Entity entity) =>
            w.WriteEntityOrGone(w.EntityManager.GetComponentData<Platform>(entity).Island);

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            Entity other = r.ReadEntity();
            if (other == entity || !em.HasComponent<Platform>(entity)) return;
            Platform p = em.GetComponentData<Platform>(entity);
            p.Island = other;
            em.SetComponentData(entity, p);
        }
    }
}
