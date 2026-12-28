using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The works under way on road segments (<see cref="RoadWorks"/>, #152): by
    /// segment, their kind, start, days, whether phased and the half being
    /// worked on, and (v2, #1745) the hours of night works, until when works
    /// that joined them close the segment all day, and whether it is open now,
    /// and (v3, #1765) what would be under way without the last widening of its bridge.
    /// After the roads, whose segments it refers to. Saves from before it have
    /// no works: their roads are open; v1 saves have no night works, and older
    /// ones than v3 remember no widening. What the
    /// works close is derived again (<see cref="RoadWorksSystem.Closures"/>).
    /// </summary>
    [SaveSection]
    public sealed class RoadWorksSaveSection : SaveSection
    {
        public override string Id => "core.roadworks";
        // v2: RoadWorks.NightFrom, NightTo, DayUntilMs and Open (night works, which leave the segment open by day; #1745).
        // v3: RoadWorks.Widened, WidenedMs and Before (an undone widening takes only its own works back; #1765).
        public override int Version => 3;
        public override int Order => 106;

        public override void Write(SaveWriter w)
        {
            List<Entity> segments = w.Owned(ComponentType.ReadOnly<RoadWorks>());
            w.Out.Write(segments.Count);
            foreach (Entity segment in segments)
            {
                RoadWorks works = w.EntityManager.GetComponentData<RoadWorks>(segment);
                w.WriteEntity(segment);
                w.Out.Write((byte)works.Kind);
                w.Out.Write(works.StartMs);
                w.Out.Write(works.Days);
                w.Out.Write(works.Phased);
                w.Out.Write(works.Phase);
                w.Out.Write(works.NightFrom);
                w.Out.Write(works.NightTo);
                w.Out.Write(works.DayUntilMs);
                w.Out.Write(works.Open);
                w.Out.Write(works.Widened);
                if (!works.Widened) continue;
                w.Out.Write(works.WidenedMs);
                w.Out.Write((byte)works.Before.Kind);
                w.Out.Write(works.Before.StartMs);
                w.Out.Write(works.Before.Days);
                w.Out.Write(works.Before.Phased);
                w.Out.Write(works.Before.NightFrom);
                w.Out.Write(works.Before.NightTo);
                w.Out.Write(works.Before.DayUntilMs);
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                var works = new RoadWorks
                {
                    Kind = (RoadWorksKind)r.In.ReadByte(),
                    StartMs = r.In.ReadInt64(),
                    Days = r.In.ReadInt32(),
                    Phased = r.In.ReadBoolean(),
                    Phase = r.In.ReadByte(),
                };

                if (r.Version >= 2)
                {
                    // Older works close their segment all day.
                    works.NightFrom = r.In.ReadInt16();
                    works.NightTo = r.In.ReadInt16();
                    works.DayUntilMs = r.In.ReadInt64();
                    works.Open = r.In.ReadBoolean() && works.Night;
                }

                if (r.Version >= 3 && r.In.ReadBoolean())
                {
                    works.Widened = true;
                    works.WidenedMs = r.In.ReadInt64();
                    works.Before = new RoadWorks.PlainWorks
                    {
                        Kind = (RoadWorksKind)r.In.ReadByte(),
                        StartMs = r.In.ReadInt64(),
                        Days = r.In.ReadInt32(),
                        Phased = r.In.ReadBoolean(),
                        NightFrom = r.In.ReadInt16(),
                        NightTo = r.In.ReadInt16(),
                        DayUntilMs = r.In.ReadInt64(),
                    };
                }

                if (segment != Entity.Null && r.EntityManager.Exists(segment) && works.Days > 0)
                {
                    r.EntityManager.AddComponentData(segment, works);
                }
            }
        }
    }
}
