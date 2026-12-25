using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Underground;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// What running the tunnels adds (<see cref="TunnelRunning"/>, #1679), by segment, after the tunnels themselves
    /// (<c>core.tunnels</c>). A save without it is from before entrances had hoods: whether its trains slow down
    /// now is looked at once.
    /// </summary>
    [SaveSection]
    public sealed class TunnelRunningSaveSection : SaveSection
    {
        public override string Id => "core.tunnel-running";
        public override int Version => 1;
        public override int Order => 590;

        public override void Write(SaveWriter w)
        {
            List<Entity> segments = w.Owned(ComponentType.ReadOnly<TunnelRunning>());
            w.Out.Write(segments.Count);
            foreach (Entity segment in segments)
            {
                TunnelRunning t = w.EntityManager.GetComponentData<TunnelRunning>(segment);
                w.WriteEntity(segment);
                w.Out.Write(t.ExtraKw);
                w.Out.Write(t.Hot);
                w.Out.Write(t.StartUntilMs);
                w.Out.Write((byte)t.StartKind);
                w.Out.Write(t.StartHood);
                w.Out.Write(t.EndUntilMs);
                w.Out.Write((byte)t.EndKind);
                w.Out.Write(t.EndHood);
                w.Out.Write(t.FittingsUntilMs);
                w.Out.Write((byte)t.Fittings);
            }

            w.Out.Write(TunnelOperationsSession.CheckOldEntrances);
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                var t = new TunnelRunning
                {
                    ExtraKw = r.In.ReadSingle(),
                    Hot = r.In.ReadBoolean(),
                    StartUntilMs = r.In.ReadInt64(),
                    StartKind = (TunnelPortalKind)r.In.ReadByte(),
                    StartHood = r.In.ReadSingle(),
                    EndUntilMs = r.In.ReadInt64(),
                    EndKind = (TunnelPortalKind)r.In.ReadByte(),
                    EndHood = r.In.ReadSingle(),
                    FittingsUntilMs = r.In.ReadInt64(),
                    Fittings = (TunnelFittings)r.In.ReadByte(),
                };
                if (segment != Entity.Null && r.EntityManager.Exists(segment)) TunnelRunning.Put(r.EntityManager, segment, t);
            }

            TunnelOperationsSession.CheckOldEntrances = r.In.ReadBoolean();
        }

        public override void ReadMissing(SaveReader r)
        {
            using EntityQuery tunnels = r.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<RoadTunnel>());
            TunnelOperationsSession.CheckOldEntrances = !tunnels.IsEmpty;
        }
    }
}
