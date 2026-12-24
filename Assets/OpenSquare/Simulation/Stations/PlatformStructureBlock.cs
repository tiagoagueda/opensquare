using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using Unity.Entities;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// What carries a drawn platform, in the save (#1398): block <c>platforms.structure</c> of each platform record in
    /// <c>transport.platforms</c> (the section keeps its version). Version 1: the carrier (<see cref="PlatformCarrier"/>,
    /// a byte), what it cost (cents), the deck added (m²) and the ground dug (m³). A platform saved without the block (an
    /// older save, an old station's not converted, a preset's put down before #1537) has no <see cref="PlatformStructure"/> and is carried as before; a carrier
    /// this game does not know reads as none.
    /// </summary>
    [StationSaveBlock]
    public sealed class PlatformStructureBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.Platform;
        public override string Key => "platforms.structure";
        public override int Version => 1;

        public override bool Has(EntityManager em, Entity entity) => em.HasComponent<PlatformStructure>(entity);

        public override void Write(SaveWriter w, Entity entity)
        {
            PlatformStructure s = w.EntityManager.GetComponentData<PlatformStructure>(entity);
            w.Out.Write((byte)s.Carrier);
            w.Out.Write(s.CostCents);
            w.Out.Write(s.AreaM2);
            w.Out.Write(s.VolumeM3);
        }

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            var s = new PlatformStructure
            {
                Carrier = (PlatformCarrier)r.In.ReadByte(),
                CostCents = r.In.ReadInt64(),
                AreaM2 = r.In.ReadSingle(),
                VolumeM3 = r.In.ReadSingle(),
            };
            if (!PlatformOffers.IsKnown(s.Carrier)) return;
            if (em.HasComponent<PlatformStructure>(entity)) em.SetComponentData(entity, s);
            else em.AddComponentData(entity, s);
        }
    }
}
