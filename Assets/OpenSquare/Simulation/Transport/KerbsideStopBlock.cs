using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Stations;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// What a drawn kerbside stop or cape was built with, in the save (#1403, <see cref="KerbsideStop"/>): block
    /// <c>street-stops.kerbside</c> of each stop record in <c>transport.street-stops</c> (the section keeps its version).
    /// Version 1: the stop signal (a byte, 1 with it), the raised road's width (m), each ramp's length (m) and the parking
    /// lane taken (a strip, −1 for none). A stop saved without it (drawn before #1403, or with a plain kerb and no signal)
    /// has none: a drawn kerbside stop without it holds no traffic and takes no parking lane.
    /// </summary>
    [StationSaveBlock]
    public sealed class KerbsideStopBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.StreetStop;
        public override string Key => "street-stops.kerbside";
        public override int Version => 1;

        public override bool Has(EntityManager em, Entity entity) => em.HasComponent<KerbsideStop>(entity);

        public override void Write(SaveWriter w, Entity entity)
        {
            KerbsideStop k = w.EntityManager.GetComponentData<KerbsideStop>(entity);
            w.Out.Write((byte)(k.HoldSignal ? 1 : 0));
            w.Out.Write(k.RaisedRoadWidth);
            w.Out.Write(k.RampMetres);
            w.Out.Write(k.ParkingStrip);
        }

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            var k = new KerbsideStop
            {
                HoldSignal = r.In.ReadByte() != 0,
                RaisedRoadWidth = r.In.ReadSingle(),
                RampMetres = r.In.ReadSingle(),
                ParkingStrip = r.In.ReadInt16(),
            };
            if (!float.IsFinite(k.RaisedRoadWidth) || k.RaisedRoadWidth < 0f) k.RaisedRoadWidth = 0f;
            if (!float.IsFinite(k.RampMetres) || k.RampMetres < 0f) k.RampMetres = 0f;
            if (k.ParkingStrip < -1) k.ParkingStrip = -1;
            if (entity == Entity.Null || !em.Exists(entity)) return;
            if (em.HasComponent<KerbsideStop>(entity)) em.SetComponentData(entity, k);
            else em.AddComponentData(entity, k);
        }
    }
}
