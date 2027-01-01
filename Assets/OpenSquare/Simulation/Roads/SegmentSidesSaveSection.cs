using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The road and track segments whose traffic keeps to other sides than the map's (issue #1729, <see cref="SegmentSides"/>).
    /// After the roads, whose cross-sections are laid out for these sides already. A city without any leaves the section
    /// out, so it saves as it did before; saves from before it have none.
    /// </summary>
    [SaveSection]
    public sealed class SegmentSidesSaveSection : SaveSection
    {
        public override string Id => "core.segment-sides";
        public override int Version => 1;
        public override int Order => 103;
        public override bool LeftOutWhenEmpty => true;

        /// <summary>The five sides in a byte, one bit each, set for the left: road, heavy rail, light rail, tram, metro.</summary>
        public static byte Pack(TrafficSides s)
        {
            int Bit(TrafficSide side, int at) => side == TrafficSide.Left ? 1 << at : 0;
            return (byte)(Bit(s.Road, 0) | Bit(s.HeavyRail, 1) | Bit(s.LightRail, 2) | Bit(s.Tram, 3) | Bit(s.Metro, 4));
        }

        public static TrafficSides Unpack(byte bits)
        {
            TrafficSide Side(int at) => (bits >> at & 1) != 0 ? TrafficSide.Left : TrafficSide.Right;
            return new TrafficSides { Road = Side(0), HeavyRail = Side(1), LightRail = Side(2), Tram = Side(3), Metro = Side(4) };
        }

        public override void Write(SaveWriter w)
        {
            List<Entity> segments = w.Owned(ComponentType.ReadOnly<SegmentSides>());
            if (segments.Count == 0) return;
            w.Out.Write(segments.Count);
            foreach (Entity segment in segments)
            {
                w.WriteEntity(segment);
                w.Out.Write(Pack(w.EntityManager.GetComponentData<SegmentSides>(segment).Sides));
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                TrafficSides sides = Unpack(r.In.ReadByte());
                if (segment != Entity.Null && r.EntityManager.Exists(segment) && r.EntityManager.HasComponent<RoadSegment>(segment))
                {
                    SegmentSides.Set(r.EntityManager, segment, sides);
                }
            }
        }
    }
}
