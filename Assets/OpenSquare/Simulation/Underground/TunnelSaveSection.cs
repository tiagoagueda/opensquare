using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Underground;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// How each road tunnel was built (<see cref="RoadTunnel"/>): its dig
    /// method and bore layout, by segment. After the roads, whose segments it
    /// refers to.
    /// </summary>
    [SaveSection]
    public sealed class TunnelSaveSection : SaveSection
    {
        public override string Id => "core.tunnels";
        // v3: RoadTunnel.Stretch (the segment split from its approaches at the portals).
        // v4: RoadTunnel.WorksStartMs and WorksDays (construction over time).
        // v5: RoadTunnel.Adr, Fire, ClosedUntilMs and NextMaintenanceDay (dangerous goods, fires, maintenance; issue #235).
        // v6: entrances and hoods, prices of equipment and entrances, age and planned renewal, form, mooring, fittings (#1679).
        // v7: RoadTunnel.Sidewalks (the road's sidewalks kept in its tunnel, or none; #1744).
        // v8: RoadTunnel.LinesPending (utility lines being laid while the tunnel is closed for it; #1745).
        // v9: RoadTunnel.Overhead and OverheadBore (how the overhead line is fixed to the roof, and the design the bores were dug for; #1757).
        // v10: RoadTunnel.LinesPendingApart and LinesApartDoneMs (lines being laid in the service bore, whose works close nothing; #1745).
        public override int Version => 10;
        public override int Order => 105;

        /// <summary>Every line this game knows.</summary>
        static readonly BoreLineSet AllLines = Every();

        static BoreLineSet Every()
        {
            BoreLineSet all = BoreLineSet.None;
            foreach (BoreLine line in BoreLines.All) all = all.With(line);
            return all;
        }

        public override void Write(SaveWriter w)
        {
            List<Entity> segments = w.Owned(ComponentType.ReadOnly<RoadTunnel>());
            w.Out.Write(segments.Count);
            foreach (Entity segment in segments)
            {
                RoadTunnel t = w.EntityManager.GetComponentData<RoadTunnel>(segment);
                w.WriteEntity(segment);
                w.Out.Write((byte)t.Method);
                w.Out.Write((byte)t.Layout);
                w.Out.Write(t.UpkeepPerYearCents);
                w.Out.Write(t.LoadKw);
                w.Out.Write(t.Stretch);
                w.Out.Write(t.WorksStartMs);
                w.Out.Write(t.WorksDays);
                w.Out.Write((byte)t.Adr);
                w.Out.Write((byte)t.Fire);
                w.Out.Write(t.ClosedUntilMs);
                w.Out.Write(t.NextMaintenanceDay);
                w.Out.Write((byte)t.PortalStart);
                w.Out.Write((byte)t.PortalEnd);
                w.Out.Write(t.HoodStart);
                w.Out.Write(t.HoodEnd);
                w.Out.Write(t.EquipmentCents);
                w.Out.Write(t.PortalsCents);
                w.Out.Write(t.EquipmentDay);
                w.Out.Write(t.RenewalDay);
                w.Out.Write((byte)t.Form);
                w.Out.Write((byte)t.Mooring);
                w.Out.Write((byte)t.Fittings);
                w.Out.Write((byte)t.Sidewalks);
                w.Out.Write((ushort)t.LinesPending);
                w.Out.Write((byte)t.Overhead);
                w.Out.Write((byte)t.OverheadBore);
                w.Out.Write((ushort)t.LinesPendingApart);
                w.Out.Write(t.LinesApartDoneMs);
            }

            // v5: tunnel operations (issue #235): the day last checked, the fires so far, what their repairs cost.
            w.Out.Write(TunnelOperationsSession.LastDay);
            w.Out.Write(TunnelOperationsSession.Fires.Length);
            foreach (int n in TunnelOperationsSession.Fires) w.Out.Write(n);
            w.Out.Write(TunnelOperationsSession.RepairsPaidCents);
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity segment = r.ReadEntity();
                var t = new RoadTunnel { Method = (DigMethod)r.In.ReadByte(), Layout = (TunnelLayout)r.In.ReadByte() };
                if (r.Version >= 2)
                {
                    t.UpkeepPerYearCents = r.In.ReadInt64();
                    t.LoadKw = r.In.ReadSingle();
                }

                if (r.Version >= 3)
                {
                    t.Stretch = r.In.ReadBoolean();
                }

                if (r.Version >= 4)
                {
                    // Older tunnels were built at once: open.
                    t.WorksStartMs = r.In.ReadInt64();
                    t.WorksDays = r.In.ReadInt32();
                }

                if (r.Version >= 5)
                {
                    // Older tunnels follow the rules' category, are not on fire and are scheduled for maintenance when next checked.
                    t.Adr = TunnelDangerousGoods.Clean((TunnelAdr)r.In.ReadByte());
                    t.Fire = (TunnelFireKind)r.In.ReadByte();
                    t.ClosedUntilMs = r.In.ReadInt64();
                    t.NextMaintenanceDay = r.In.ReadInt64();
                }

                if (r.Version >= 6)
                {
                    // Older tunnels: entrances as the game would pick but no hoods, and equipment counted as new when next checked.
                    t.PortalStart = (TunnelPortalKind)r.In.ReadByte();
                    t.PortalEnd = (TunnelPortalKind)r.In.ReadByte();
                    t.HoodStart = r.In.ReadSingle();
                    t.HoodEnd = r.In.ReadSingle();
                    t.EquipmentCents = r.In.ReadInt64();
                    t.PortalsCents = r.In.ReadInt64();
                    t.EquipmentDay = r.In.ReadInt64();
                    t.RenewalDay = r.In.ReadInt64();
                    t.Form = (TunnelForm)r.In.ReadByte();
                    t.Mooring = (TunnelMooring)r.In.ReadByte();
                    t.Fittings = (TunnelFittings)r.In.ReadByte();
                }

                if (r.Version >= 7)
                {
                    // Older tunnels: no choice was kept, so people walk through as before and the bore is as it was dug.
                    var sidewalks = (TunnelSidewalks)r.In.ReadByte();
                    t.Sidewalks = System.Enum.IsDefined(typeof(TunnelSidewalks), sidewalks) ? sidewalks : TunnelSidewalks.Unchosen;
                }

                if (r.Version >= 8)
                {
                    // Older tunnels: no line is being laid. Bits of lines this game does not know are dropped.
                    t.LinesPending = (BoreLineSet)r.In.ReadUInt16() & AllLines;
                }

                if (r.Version >= 9)
                {
                    // Older tunnels: no choice was kept, so the bores stay as dug, a wired line is drawn with what fits them and its trains keep their speed.
                    t.Overhead = Overhead(r.In.ReadByte());
                    t.OverheadBore = Overhead(r.In.ReadByte());
                }

                if (r.Version >= 10)
                {
                    // Older tunnels: no works in a service bore. Every line being laid waits for the tunnel to open, as it did.
                    t.LinesPendingApart = (BoreLineSet)r.In.ReadUInt16() & t.LinesPending;
                    t.LinesApartDoneMs = System.Math.Max(0L, r.In.ReadInt64());
                }

                if (segment != Entity.Null && r.EntityManager.Exists(segment))
                {
                    r.EntityManager.AddComponentData(segment, t);
                }
            }

            TunnelOperationsSession.Reset();
            if (r.Version >= 5)
            {
                TunnelOperationsSession.LastDay = r.In.ReadInt64();
                int kinds = r.In.ReadInt32();
                if (kinds < 0 || kinds > 64)
                {
                    throw new System.IO.InvalidDataException($"The save counts {kinds} kinds of tunnel fire.");
                }

                for (int k = 0; k < kinds; k++)
                {
                    int n = r.In.ReadInt32();
                    if (k < TunnelOperationsSession.Fires.Length) TunnelOperationsSession.Fires[k] = n;
                }

                TunnelOperationsSession.RepairsPaidCents = r.In.ReadInt64();
            }
        }

        /// <summary>A design read back; one this game does not know is no choice.</summary>
        static TunnelOverhead Overhead(byte saved) =>
            System.Enum.IsDefined(typeof(TunnelOverhead), saved) ? (TunnelOverhead)saved : TunnelOverhead.Unchosen;

        /// <summary>A save without tunnels' section: tunnel operations start afresh.</summary>
        public override void ReadMissing(SaveReader r) => TunnelOperationsSession.Reset();
    }
}
