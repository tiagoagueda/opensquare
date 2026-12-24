using OpenSquare.Core.Networks;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// A placed part's detail in the save (#1390): block <c>parts.detail</c> of each part record in
    /// <c>transport.parts</c> (the section keeps its version). Version 1: how far it stands from the edge, a people's
    /// crossing's warning, the screen doors' door layout (car metres, doors a car, door width), then when it was built
    /// and what was paid (<see cref="NetworkBuilt"/>, for undo). A part saved without the block (a box, an older save) has
    /// no detail: it stands against the platform's edge, and cannot be undone.
    /// </summary>
    [StationSaveBlock]
    public sealed class StationPartDetailBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.Part;
        public override string Key => "parts.detail";
        public override int Version => 1;

        public override bool Has(EntityManager em, Entity entity) => em.HasComponent<StationPartDetail>(entity) || em.HasComponent<NetworkBuilt>(entity);

        public override void Write(SaveWriter w, Entity entity)
        {
            EntityManager em = w.EntityManager;
            StationPartDetail d = em.HasComponent<StationPartDetail>(entity) ? em.GetComponentData<StationPartDetail>(entity) : default;
            w.Out.Write(d.FromEdge);
            w.Out.Write(d.WarningSeconds);
            w.Out.Write(d.DoorCarMetres);
            w.Out.Write(d.DoorsPerCar);
            w.Out.Write(d.DoorWidthMm);
            NetworkBuilt.Write(w.Out, em, entity);
        }

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            var d = new StationPartDetail
            {
                FromEdge = r.In.ReadSingle(),
                WarningSeconds = r.In.ReadSingle(),
                DoorCarMetres = r.In.ReadSingle(),
                DoorsPerCar = r.In.ReadInt32(),
                DoorWidthMm = r.In.ReadInt32(),
            };
            if (em.HasComponent<StationPartDetail>(entity)) em.SetComponentData(entity, d);
            else em.AddComponentData(entity, d);
            NetworkBuilt.Read(r.In, em, entity);
        }
    }
}
