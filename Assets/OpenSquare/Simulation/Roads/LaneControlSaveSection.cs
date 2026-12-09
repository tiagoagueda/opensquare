using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Lane controls (issue #926, <see cref="LaneControlEntry"/>): by segment, each reversible lane
    /// (its strip, gear, hours the other way, the way it runs now and when its clearing began) and
    /// whether the road is taken in turns. After the roads, whose segments it refers to, and before
    /// the traffic, whose lanes are built with each reversible lane the way it runs. Version 2 adds
    /// the player's hours each way and the greens of a road taken in turns; a version 1 control runs
    /// its drawn way the rest of the day, with the usual greens. Saves from before it have none.
    /// </summary>
    [SaveSection]
    public sealed class LaneControlSaveSection : SaveSection
    {
        public override string Id => "core.lane-controls";
        public override int Version => 2;
        public override int Order => 108;

        /// <summary>Most controls a segment may have in a save (a road has far fewer strips).</summary>
        const int MaxPerSegment = 64;

        public override void Write(SaveWriter w)
        {
            List<Entity> segments = w.Owned(ComponentType.ReadOnly<LaneControlEntry>(), ComponentType.ReadOnly<RoadSegment>());
            w.Out.Write(segments.Count);
            foreach (Entity segment in segments)
            {
                List<LaneControlEntry> entries = LaneControlEditor.Get(w.EntityManager, segment);
                w.WriteEntity(segment);
                w.Out.Write((byte)entries.Count);
                foreach (LaneControlEntry e in entries)
                {
                    w.Out.Write((byte)e.Kind);
                    w.Out.Write(e.Strip);
                    w.Out.Write((byte)e.Gear);
                    w.Out.Write((byte)e.Applied);
                    w.Out.Write(e.From);
                    w.Out.Write(e.To);
                    w.Out.Write(e.ClearingSince);
                    w.Out.Write(e.DrawnFrom); // version 2
                    w.Out.Write(e.DrawnTo);
                    w.Out.Write(e.GreenForward);
                    w.Out.Write(e.GreenBackward);
                }
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            if (count < 0 || count > BoundedRead.MaxItems) throw new System.IO.InvalidDataException("The save is damaged (its lane controls).");
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                int n = r.In.ReadByte();
                var entries = new List<LaneControlEntry>(n);
                for (int k = 0; k < n; k++)
                {
                    var e = new LaneControlEntry
                    {
                        Kind = (LaneControlKind)r.In.ReadByte(),
                        Strip = r.In.ReadByte(),
                        Gear = (ReversibleGear)r.In.ReadByte(),
                        Applied = (LaneDirection)r.In.ReadByte(),
                        From = r.In.ReadUInt16(),
                        To = r.In.ReadUInt16(),
                        ClearingSince = r.In.ReadInt64(),
                    };
                    if (r.Version >= 2)
                    {
                        e.DrawnFrom = r.In.ReadUInt16();
                        e.DrawnTo = r.In.ReadUInt16();
                        e.GreenForward = r.In.ReadUInt16();
                        e.GreenBackward = r.In.ReadUInt16();
                    }

                    // Hours each way that overlap, or greens out of bounds: as a version 1 control.
                    if (e.DrawnFrom >= LaneControlRules.MinutesPerDay || e.DrawnTo >= LaneControlRules.MinutesPerDay ||
                        LaneControlRules.Overlap(e.DrawnWindow, e.Window))
                    {
                        e.DrawnFrom = e.DrawnTo = 0;
                    }

                    if (e.GreenForward > LaneControlRules.MaxGreenSeconds) e.GreenForward = 0;
                    if (e.GreenBackward > LaneControlRules.MaxGreenSeconds) e.GreenBackward = 0;

                    // Only what this build knows, within the day.
                    bool known = e.Kind == LaneControlKind.Reversible || e.Kind == LaneControlKind.Alternating;
                    if (!known || e.From >= LaneControlRules.MinutesPerDay || e.To >= LaneControlRules.MinutesPerDay || e.Applied > LaneDirection.Both ||
                        e.Gear > ReversibleGear.Barrier || entries.Count >= MaxPerSegment)
                    {
                        continue;
                    }

                    entries.Add(e);
                }

                if (segment != Entity.Null && r.EntityManager.Exists(segment) && r.EntityManager.HasComponent<RoadSegment>(segment))
                {
                    LaneControlEditor.Write(r.EntityManager, segment, entries);
                }
            }
        }
    }
}
