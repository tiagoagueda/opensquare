using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Drawn street stops (#1401, <see cref="StreetStop"/>): on bus stops the transport facilities section saves, by their
    /// persistent ids, each one's segment, stretch, strip, side, way vehicles run, layout, who calls, flags, berths, place
    /// across, waiting room's width, longest vehicle, height (mm), what was paid and when it was drawn; then its blocks
    /// (<see cref="StationSaveBlock"/> of <see cref="StationRecord.StreetStop"/>): the island and kerbside lanes (T2, T3) add
    /// their state there, with versions of their own, and this section keeps its version 1. A save without it has no drawn
    /// street stops: its bus stops are old street stops (#1404, C11). A stop whose segment is not in the save loses its drawing.
    /// </summary>
    [SaveSection]
    public sealed class StreetStopSaveSection : SaveSection
    {
        public override string Id => "transport.street-stops";
        public override int Version => 1;

        /// <summary>After the roads and the transport facilities it adds to.</summary>
        public override int Order => 168;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            var stops = new List<Entity>();
            foreach (Entity e in w.Owned(ComponentType.ReadOnly<StreetStop>(), ComponentType.ReadOnly<TransportFacility>()))
            {
                if (TransportEditor.IsDrawnStreetStop(em, e)) stops.Add(e);
            }

            w.Out.Write(stops.Count);
            foreach (Entity e in stops)
            {
                StreetStop s = em.GetComponentData<StreetStop>(e);
                w.WriteEntity(e);
                w.WriteEntity(s.Segment);
                w.Out.Write(s.From);
                w.Out.Write(s.To);
                w.Out.Write(s.Strip);
                w.Out.Write(s.Side);
                w.Out.Write(s.Runs);
                w.Out.Write((byte)s.Layout);
                w.Out.Write((byte)s.Serves);
                w.Out.Write((byte)s.Flags);
                w.Out.Write(s.Berths);
                w.Out.Write(s.Across);
                w.Out.Write(s.PlatformWidth);
                w.Out.Write(s.VehicleMetres);
                w.Out.Write(s.HeightMm);
                w.Out.Write(s.PaidCents);
                w.Out.Write(s.DrawnMs);
                StationSaveBlocks.Write(w, StationRecord.StreetStop, e);
            }
        }

        /// <summary>The bytes of one stop before its blocks.</summary>
        const int RecordBytes = 8 + 8 + 4 + 4 + 2 + 1 + 1 + 1 + 1 + 1 + 1 + 4 + 4 + 4 + 2 + 8 + 8;

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(RecordBytes + 4, 1 << 20, "street stops");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                Entity segment = r.ReadEntity();
                var s = new StreetStop
                {
                    Segment = segment,
                    From = r.In.ReadSingle(),
                    To = r.In.ReadSingle(),
                    Strip = r.In.ReadInt16(),
                    Side = r.In.ReadSByte(),
                    Runs = r.In.ReadSByte(),
                };
                byte layout = r.In.ReadByte(), serves = r.In.ReadByte(), flags = r.In.ReadByte();
                s.Layout = StreetStopLayouts.IsKnown(layout) ? (StreetStopLayout)layout : StreetStopLayout.Kerbside;
                s.Serves = (StreetStopServes)(serves & (byte)(StreetStopServes.Buses | StreetStopServes.Trams));
                if (s.Serves == StreetStopServes.None) s.Serves = StreetStopServes.Buses;
                s.Flags = (StreetStopFlags)(flags & (byte)(StreetStopFlags.StepFreeBoarding | StreetStopFlags.Shelter | StreetStopFlags.Validators));
                s.Berths = r.In.ReadByte();
                if (s.Berths == 0) s.Berths = 1;
                s.Across = r.In.ReadSingle();
                s.PlatformWidth = r.In.ReadSingle();
                s.VehicleMetres = r.In.ReadSingle();
                s.HeightMm = r.In.ReadUInt16();
                s.PaidCents = r.In.ReadInt64();
                s.DrawnMs = r.In.ReadInt64();
                s.Side = (sbyte)(s.Side >= 0 ? 1 : -1);
                s.Runs = (sbyte)(s.Runs > 0 ? 1 : s.Runs < 0 ? -1 : 0);

                bool stop = e != Entity.Null && em.Exists(e) && em.HasComponent<TransportFacility>(e);
                bool road = segment != Entity.Null && em.Exists(segment) && em.HasComponent<RoadSegment>(segment);
                bool sane = float.IsFinite(s.From) && float.IsFinite(s.To) && s.To > s.From && float.IsFinite(s.Across) &&
                    float.IsFinite(s.PlatformWidth) && float.IsFinite(s.VehicleMetres);
                bool keep = stop && road && sane;
                if (stop && !keep)
                {
                    r.Warnings.Add("A drawn street stop's road is not in the save; it is an old street stop again.");
                }

                if (keep)
                {
                    if (em.HasComponent<StreetStop>(e)) em.SetComponentData(e, s);
                    else em.AddComponentData(e, s);
                }

                StationSaveBlocks.Read(r, StationRecord.StreetStop, keep ? e : Entity.Null);
            }
        }
    }
}
