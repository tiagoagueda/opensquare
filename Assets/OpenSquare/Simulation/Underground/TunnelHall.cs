using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// A stretch of tunnel widened for platforms (#1679): a bus station or tram stop on a road below ground, or a pair of rescue
    /// platforms in a long railway tunnel (<see cref="TunnelHalls"/>). It stands by its place, not by its segment, so a
    /// road cut or renamed keeps it. Its way is <see cref="TunnelHallPoint"/>, its stairs <see cref="StationEntrance"/>.
    /// Its equipment is counted with the tunnel's own (<see cref="RoadTunnel.EquipmentCents"/>).
    /// </summary>
    public struct TunnelHall : IComponentData
    {
        public TunnelHallShape Shape;

        /// <summary>What it cost, and the part of it that is equipment, cents.</summary>
        public long CostCents, EquipmentCents;

        /// <summary>Calendar time its works are done; 0 once open.</summary>
        public long WorksUntilMs;

        public readonly bool Open => WorksUntilMs == 0;
    }

    /// <summary>The running surface through a <see cref="TunnelHall"/>, from end to end.</summary>
    [InternalBufferCapacity(4)]
    public struct TunnelHallPoint : IBufferElementData
    {
        public float3 Position;
    }

    /// <summary>The widened stretches of tunnels (#1679). A save without it has none.</summary>
    [SaveSection]
    public sealed class TunnelHallSaveSection : SaveSection
    {
        public override string Id => "underground.tunnel-halls";
        public override int Version => 1;
        public override int Order => 593;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<TunnelHall>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> halls = w.Owned(ComponentType.ReadOnly<TunnelHall>());
            w.Out.Write(halls.Count);
            foreach (Entity e in halls)
            {
                TunnelHall h = em.GetComponentData<TunnelHall>(e);
                TunnelHallShape s = h.Shape;
                w.WriteOwned(e);
                w.Out.Write((byte)s.Kind);
                w.Out.Write(s.Box);
                w.Out.Write(s.Length);
                w.Out.Write(s.WayHalf);
                w.Out.Write(s.BoreHalf);
                w.Out.Write(s.Spacing);
                w.Out.Write(s.Bottom);
                w.Out.Write(s.Top);
                w.Out.Write(s.PlatformLeft);
                w.Out.Write(s.PlatformRight);
                w.Out.Write(h.CostCents);
                w.Out.Write(h.EquipmentCents);
                w.Out.Write(h.WorksUntilMs);
                DynamicBuffer<TunnelHallPoint> way = em.GetBuffer<TunnelHallPoint>(e, true);
                w.Out.Write(way.Length);
                foreach (TunnelHallPoint p in way) w.Write(p.Position);
                DynamicBuffer<StationEntrance> stairs = em.GetBuffer<StationEntrance>(e, true);
                w.Out.Write(stairs.Length);
                foreach (StationEntrance x in stairs)
                {
                    w.Write(x.Position);
                    w.Out.Write(x.Yaw);
                }
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var hall = new TunnelHall
                {
                    Shape = new TunnelHallShape
                    {
                        Kind = (TunnelHallKind)r.In.ReadByte(),
                        Box = r.In.ReadBoolean(),
                        Length = r.In.ReadSingle(),
                        WayHalf = r.In.ReadSingle(),
                        BoreHalf = r.In.ReadSingle(),
                        Spacing = r.In.ReadSingle(),
                        Bottom = r.In.ReadSingle(),
                        Top = r.In.ReadSingle(),
                        PlatformLeft = r.In.ReadBoolean(),
                        PlatformRight = r.In.ReadBoolean(),
                    },
                    CostCents = r.In.ReadInt64(),
                    EquipmentCents = r.In.ReadInt64(),
                    WorksUntilMs = r.In.ReadInt64(),
                };
                var way = new float3[r.ReadCount(12, 4096, "a tunnel hall's way")];
                for (int k = 0; k < way.Length; k++) way[k] = r.ReadFloat3();
                var stairs = new StationEntrance[r.ReadCount(16, 64, "a tunnel hall's ways out")];
                for (int k = 0; k < stairs.Length; k++) stairs[k] = new StationEntrance { Position = r.ReadFloat3(), Yaw = r.In.ReadSingle() };
                if (e != Entity.Null && em.Exists(e)) TunnelHallEditor.Fill(em, e, hall, way, stairs);
            }
        }
    }
}
