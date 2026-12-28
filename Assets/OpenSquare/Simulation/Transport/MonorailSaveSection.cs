using System.Collections.Generic;
using OpenSquare.Core.Saving;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Monorails (issue #199): the network's version, next line number and
    /// the month its riders are counted for, then every line by persistent id
    /// with its number, type, colour, trains, cost, riders, fares and running
    /// costs this month and last, and its beam as built (stations, piers and
    /// points of curves), then (version 2, issue #1145) the line it starts on,
    /// how many of its beam points are that line's and how it joins it, then
    /// (version 3) the same for the line it ends on, then (version 4, issue
    /// #1145) whether it was built before depots; then the next depot number and
    /// every depot by persistent id with its number, type, the line it leaves,
    /// its switch, yard, bays, lengths and cost, and its access beam. A line
    /// read from a save before version 4 is marked as built before depots, so it
    /// keeps running all its trains. Then (version 5, #1400) every monorail station's stretch of beam by persistent id
    /// (<see cref="Stations.MonorailStationBeam"/>: its line, its place among the line's stations, its point, its curve,
    /// edge offset and speed, and the two platforms it was built with), and every line's calls in line order (the
    /// station, the platform out and the platform back, and the flags of each). A save before version 5 opens with
    /// none: its stations get legacy, exempt platforms (<see cref="Stations.MonorailStations.AdoptAll"/>).
    /// Then (version 6, #1679) every line's tunnels in line order (<see cref="Underground.LineTunnels.Write"/>); before it, none.
    /// Then (version 7, #1765) every line's bridges in line order (<see cref="LineBridges.Write"/>); before it, none.
    /// Trains' places are not saved: they follow from the clock. A save
    /// without the section opens with none.
    /// </summary>
    [SaveSection]
    public sealed class MonorailSaveSection : SaveSection
    {
        public override string Id => "transport.monorails";
        public override int Version => 7;

        /// <summary>After the transport facilities (160) and the cable cars (161).</summary>
        public override int Order => 163;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<MonorailLine>(), ComponentType.ReadOnly<MonorailDepot>(), ComponentType.ReadOnly<Stations.MonorailStationBeam>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            MonorailNetwork network = MonorailEditor.GetNetwork(em);
            w.Out.Write(network.Version);
            w.Out.Write(network.NextNumber);
            w.Out.Write(network.Month);

            List<Entity> lines = w.Owned(ComponentType.ReadOnly<MonorailLine>());
            w.Out.Write(lines.Count);
            foreach (Entity e in lines)
            {
                MonorailLine line = em.GetComponentData<MonorailLine>(e);
                w.WriteOwned(e);
                w.Out.Write(line.Number);
                w.Out.Write(line.Type.ToString());
                w.Out.Write(line.Colour);
                w.Out.Write(line.Trains);
                w.Out.Write(line.CostCents);
                w.Out.Write(line.RidersThisMonth);
                w.Out.Write(line.RidersLastMonth);
                w.Out.Write(line.FaresThisMonthCents);
                w.Out.Write(line.FaresLastMonthCents);
                w.Out.Write(line.RunningThisMonthCents);
                w.Out.Write(line.RunningLastMonthCents);
                DynamicBuffer<MonorailBeamPoint> beam = em.GetBuffer<MonorailBeamPoint>(e, true);
                w.Out.Write(beam.Length);
                foreach (MonorailBeamPoint p in beam)
                {
                    w.Write(p.Position);
                    w.Out.Write(p.Station);
                    w.Out.Write(p.Pier);
                }

                w.Out.Write(line.Host);
                w.Out.Write(line.Shared);
                w.Out.Write(line.Join);
                w.Out.Write(line.EndHost);
                w.Out.Write(line.EndShared);
                w.Out.Write(line.EndJoin);
                w.Out.Write(line.NoDepot);
            }

            // Version 4 (#1145): the depots.
            w.Out.Write(network.NextDepot);
            List<Entity> depots = w.Owned(ComponentType.ReadOnly<MonorailDepot>());
            w.Out.Write(depots.Count);
            foreach (Entity e in depots)
            {
                MonorailDepot d = em.GetComponentData<MonorailDepot>(e);
                w.WriteOwned(e);
                w.Out.Write(d.Number);
                w.Out.Write(d.Type.ToString());
                w.Out.Write(d.Line);
                w.Out.Write(d.Switch);
                w.Write(d.SwitchPosition);
                w.Write(d.SwitchDirection);
                w.Out.Write(d.Side);
                w.Write(d.Yard);
                w.Out.Write(d.YardY);
                w.Write(d.YardDirection);
                w.Out.Write(d.YardLength);
                w.Out.Write(d.YardWidth);
                w.Out.Write(d.Bays);
                w.Out.Write(d.AccessMetres);
                w.Out.Write(d.RampMetres);
                w.Out.Write(d.CostCents);
                DynamicBuffer<MonorailDepotPoint> access = em.GetBuffer<MonorailDepotPoint>(e, true);
                w.Out.Write(access.Length);
                foreach (MonorailDepotPoint p in access)
                {
                    w.Write(p.Position);
                    w.Out.Write(p.Pier);
                }
            }

            // Version 5 (#1400): the stations' stretches of beam, then each line's calls.
            List<Entity> beams = w.Owned(ComponentType.ReadOnly<Stations.MonorailStationBeam>());
            w.Out.Write(beams.Count);
            foreach (Entity e in beams)
            {
                Stations.MonorailStationBeam b = em.GetComponentData<Stations.MonorailStationBeam>(e);
                w.WriteOwned(e);
                w.WriteEntityOrGone(b.Line);
                w.Out.Write(b.Index);
                w.Write(b.At);
                w.Write(b.Curve.A);
                w.Write(b.Curve.B);
                w.Write(b.Curve.C);
                w.Write(b.Curve.D);
                w.Out.Write(b.EdgeOffset);
                w.Out.Write(b.SpeedKmh);
                w.WriteEntityOrGone(b.Right);
                w.WriteEntityOrGone(b.Left);
            }

            foreach (Entity e in lines)
            {
                if (!em.HasBuffer<LineCall>(e))
                {
                    w.Out.Write(0);
                    continue;
                }

                DynamicBuffer<LineCall> calls = em.GetBuffer<LineCall>(e, true);
                w.Out.Write(calls.Length);
                foreach (LineCall c in calls)
                {
                    w.WriteEntityOrGone(c.Stop);
                    w.WriteEntityOrGone(c.Platform);
                    w.WriteEntityOrGone(c.PlatformBack);
                    w.Out.Write((byte)c.Flags);
                }
            }

            // Version 6 (#1679): the lines' tunnels.
            foreach (Entity e in lines) Underground.LineTunnels.Write(w, e);

            // Version 7 (#1765): the lines' bridges.
            foreach (Entity e in lines) LineBridges.Write(w, e);
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            Entity network = MonorailEditor.GetOrCreateNetwork(em);
            var net = new MonorailNetwork
            {
                Version = r.In.ReadUInt32(),
                NextNumber = r.In.ReadInt32(),
                Month = r.In.ReadInt64(),
                NextDepot = 1,
            };

            int count = r.In.ReadInt32();
            var read = new List<Entity>(System.Math.Max(0, System.Math.Min(count, 1 << 16)));
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                read.Add(e);
                var line = new MonorailLine
                {
                    Number = r.In.ReadInt32(),
                    Type = new FixedString32Bytes(r.In.ReadString()),
                    Colour = r.In.ReadInt32(),
                    Trains = r.In.ReadInt32(),
                    CostCents = r.In.ReadInt64(),
                    RidersThisMonth = r.In.ReadInt32(),
                    RidersLastMonth = r.In.ReadInt32(),
                    FaresThisMonthCents = r.In.ReadInt64(),
                    FaresLastMonthCents = r.In.ReadInt64(),
                    RunningThisMonthCents = r.In.ReadInt64(),
                    RunningLastMonthCents = r.In.ReadInt64(),
                };
                int points = r.In.ReadInt32();
                var beam = new List<MonorailBeamPoint>(points);
                for (int p = 0; p < points; p++)
                {
                    beam.Add(new MonorailBeamPoint { Position = r.ReadFloat3(), Station = r.In.ReadBoolean(), Pier = r.In.ReadBoolean() });
                }

                // Version 1 lines all ran on their own beams.
                if (r.Version >= 2)
                {
                    line.Host = r.In.ReadInt32();
                    line.Shared = r.In.ReadInt32();
                    line.Join = r.In.ReadByte();
                }

                // Before version 3 no line ended on another.
                if (r.Version >= 3)
                {
                    line.EndHost = r.In.ReadInt32();
                    line.EndShared = r.In.ReadInt32();
                    line.EndJoin = r.In.ReadByte();
                }

                // Lines from before depots (#1145) keep running all their trains.
                line.NoDepot = r.Version >= 4 ? r.In.ReadBoolean() : true;

                em.AddComponentData(e, line);
                DynamicBuffer<MonorailBeamPoint> buffer = em.AddBuffer<MonorailBeamPoint>(e);
                foreach (MonorailBeamPoint p in beam)
                {
                    buffer.Add(p);
                }
            }

            if (r.Version >= 4)
            {
                net.NextDepot = r.In.ReadInt32();
                int depots = r.In.ReadInt32();
                for (int i = 0; i < depots; i++)
                {
                    Entity e = r.ReadEntity();
                    var d = new MonorailDepot
                    {
                        Number = r.In.ReadInt32(),
                        Type = new FixedString32Bytes(r.In.ReadString()),
                        Line = r.In.ReadInt32(),
                        Switch = r.In.ReadBoolean(),
                        SwitchPosition = r.ReadFloat3(),
                        SwitchDirection = r.ReadFloat2(),
                        Side = r.In.ReadSingle(),
                        Yard = r.ReadFloat3(),
                        YardY = r.In.ReadSingle(),
                        YardDirection = r.ReadFloat2(),
                        YardLength = r.In.ReadSingle(),
                        YardWidth = r.In.ReadSingle(),
                        Bays = r.In.ReadInt32(),
                        AccessMetres = r.In.ReadSingle(),
                        RampMetres = r.In.ReadSingle(),
                        CostCents = r.In.ReadInt64(),
                    };
                    int points = r.In.ReadInt32();
                    var access = new List<MonorailDepotPoint>(points);
                    for (int p = 0; p < points; p++)
                    {
                        access.Add(new MonorailDepotPoint { Position = r.ReadFloat3(), Pier = r.In.ReadBoolean() });
                    }

                    em.AddComponentData(e, d);
                    DynamicBuffer<MonorailDepotPoint> buffer = em.AddBuffer<MonorailDepotPoint>(e);
                    foreach (MonorailDepotPoint p in access)
                    {
                        buffer.Add(p);
                    }
                }
            }

            if (r.Version >= 5)
            {
                int beams = r.ReadCount(8 * 2 + 4 + 12 * 5 + 4 * 2 + 8 * 2, 1 << 16, "monorail stations");
                for (int i = 0; i < beams; i++)
                {
                    Entity e = r.ReadEntity();
                    var b = new Stations.MonorailStationBeam
                    {
                        Line = r.ReadEntity(),
                        Index = r.In.ReadInt32(),
                        At = r.ReadFloat3(),
                        Curve = new OpenSquare.Core.Roads.Bezier3(r.ReadFloat3(), r.ReadFloat3(), r.ReadFloat3(), r.ReadFloat3()),
                        EdgeOffset = r.In.ReadSingle(),
                        SpeedKmh = r.In.ReadSingle(),
                        Right = r.ReadEntity(),
                        Left = r.ReadEntity(),
                    };
                    if (e != Entity.Null && em.Exists(e)) em.AddComponentData(e, b);
                }

                foreach (Entity e in read)
                {
                    int calls = r.ReadCount(8 * 3 + 1, 1 << 12, "monorail calls");
                    var list = new List<LineCall>(calls);
                    for (int c = 0; c < calls; c++)
                    {
                        list.Add(new LineCall { Stop = r.ReadEntity(), Platform = r.ReadEntity(), PlatformBack = r.ReadEntity(), Flags = (LineCallFlags)r.In.ReadByte() });
                    }

                    if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<MonorailLine>(e)) continue;
                    DynamicBuffer<LineCall> buffer = em.AddBuffer<LineCall>(e);
                    foreach (LineCall c in list) buffer.Add(c);
                }
            }

            if (r.Version >= 6)
            {
                foreach (Entity e in read) Underground.LineTunnels.Read(r, e);
                Underground.LineTunnels.Loaded();
            }

            if (r.Version >= 7)
            {
                foreach (Entity e in read) LineBridges.Read(r, e);
            }

            LineBridges.Touch();
            em.SetComponentData(network, net);
            MonorailSystem.Of(em.World)?.Invalidate();
        }

        public override void ReadMissing(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            em.SetComponentData(MonorailEditor.GetOrCreateNetwork(em), new MonorailNetwork { NextNumber = 1, NextDepot = 1 });
            MonorailSystem.Of(em.World)?.Invalidate();
        }
    }
}
