using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Underground;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The tunnel mouths that go straight into a hillside, and the works that change how a line comes to one (#1763,
    /// <see cref="TunnelRunning.ApproachStart"/>), by segment, after <c>core.tunnel-running</c>. A save without it is from before
    /// there was a choice, or has no such mouth: every mouth is where it was built, at the end of its cutting.
    /// </summary>
    [SaveSection]
    public sealed class TunnelMouthsSaveSection : SaveSection
    {
        public override string Id => "core.tunnel-mouths";
        public override int Version => 1;
        public override int Order => 592;
        public override bool LeftOutWhenEmpty => true;

        public override void Write(SaveWriter w)
        {
            var segments = new List<Entity>();
            foreach (Entity segment in w.Owned(ComponentType.ReadOnly<TunnelRunning>()))
            {
                if (w.EntityManager.GetComponentData<TunnelRunning>(segment).HasMouths) segments.Add(segment);
            }

            if (segments.Count == 0) return;
            w.Out.Write(segments.Count);
            foreach (Entity segment in segments)
            {
                TunnelRunning t = w.EntityManager.GetComponentData<TunnelRunning>(segment);
                w.WriteEntity(segment);
                w.Out.Write((byte)t.ApproachStart);
                w.Out.Write((byte)t.ApproachEnd);
                w.Out.Write(t.ApproachStartUntilMs);
                w.Out.Write(t.ApproachEndUntilMs);
                w.Out.Write(t.ApproachStartPaidCents);
                w.Out.Write(t.ApproachEndPaidCents);
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                byte start = r.In.ReadByte(), end = r.In.ReadByte();
                long startUntil = r.In.ReadInt64(), endUntil = r.In.ReadInt64(), startPaid = r.In.ReadInt64(), endPaid = r.In.ReadInt64();
                if (segment == Entity.Null || !r.EntityManager.Exists(segment)) continue;
                TunnelRunning t = TunnelRunning.Of(r.EntityManager, segment);
                t.ApproachStart = start == (byte)MouthApproach.Straight ? MouthApproach.Straight : MouthApproach.Auto;
                t.ApproachEnd = end == (byte)MouthApproach.Straight ? MouthApproach.Straight : MouthApproach.Auto;
                (t.ApproachStartUntilMs, t.ApproachEndUntilMs) = (startUntil, endUntil);
                (t.ApproachStartPaidCents, t.ApproachEndPaidCents) = (startPaid, endPaid);
                TunnelRunning.Put(r.EntityManager, segment, t);
            }
        }
    }
}
