using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The way onto a drawn island or median stop in the save (#1402, <see cref="StreetStopIsland"/>): block
    /// <c>street-stops.island</c> of each stop record in <c>transport.street-stops</c> (the section keeps its version 1).
    /// Version 1: how riders cross (<see cref="IslandCrossingKind"/>: 0 none, 1 a junction's crossing, 2 a new signalled
    /// crossing, 3 a new zebra; append only), the island's end it is at (−1, +1), the crossing's node (0 when gone) and each
    /// ramp's length (m). Written only for island and median stops, so other stops and older saves read as before; a kind
    /// this game does not know reads as none.
    /// </summary>
    [StationSaveBlock]
    public sealed class StreetStopIslandBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.StreetStop;
        public override string Key => "street-stops.island";
        public override int Version => 1;

        public override bool Has(EntityManager em, Entity entity) => em.HasComponent<StreetStopIsland>(entity);

        public override void Write(SaveWriter w, Entity entity)
        {
            StreetStopIsland island = w.EntityManager.GetComponentData<StreetStopIsland>(entity);
            w.Out.Write((byte)island.Crossing);
            w.Out.Write(island.End);
            w.WriteEntityOrGone(island.Node);
            w.Out.Write(island.RampMetres);
        }

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            byte crossing = r.In.ReadByte();
            sbyte end = r.In.ReadSByte();
            Entity node = r.ReadEntity();
            float ramp = r.In.ReadSingle();
            var island = new StreetStopIsland
            {
                Crossing = crossing <= (byte)IslandCrossingKind.Zebra ? (IslandCrossingKind)crossing : IslandCrossingKind.None,
                End = (sbyte)(end >= 0 ? 1 : -1),
                Node = node != Entity.Null && em.Exists(node) ? node : Entity.Null,
                RampMetres = float.IsFinite(ramp) && ramp > 0f ? ramp : 0f,
            };
            if (em.HasComponent<StreetStopIsland>(entity)) em.SetComponentData(entity, island);
            else em.AddComponentData(entity, island);
        }
    }
}
