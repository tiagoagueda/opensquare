using System.Collections.Generic;
using OpenSquare.Core.Saving;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Funiculars (<see cref="Funicular"/>): type, number, stations, the track
    /// as surveyed, the tick it opened (where the cars are follows from it),
    /// what it cost, and today's and yesterday's riders, fares and costs, from
    /// version 2 its colour (#828), and from version 3 its track's points in
    /// plan round its bends (#1144; none for a straight line), from version 4
    /// where its grade changes and its tunnels (#1679; none on the ground), and from version 5 its bridges (#1765,
    /// <see cref="LineBridges.Write"/>; none before: an older line stays on its bank as built). A save without
    /// it opens with no funiculars.
    /// </summary>
    [SaveSection]
    public sealed class FunicularSaveSection : SaveSection
    {
        public override string Id => "transport.funiculars";
        public override int Version => 5;

        /// <summary>After the transport facilities (160) and the malls (165).</summary>
        public override int Order => 166;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<Funicular>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> lines = w.Owned(ComponentType.ReadOnly<Funicular>());
            w.Out.Write(lines.Count);
            foreach (Entity e in lines)
            {
                Funicular f = em.GetComponentData<Funicular>(e);
                w.WriteOwned(e);
                w.Out.Write(f.Type.ToString());
                w.Out.Write(f.Number);
                w.Write(f.Bottom);
                w.Write(f.Top);
                w.Out.Write(f.LengthM);
                w.Out.Write(f.RiseM);
                w.Out.Write(f.SteepestPct);
                w.Out.Write(f.OpenedTick);
                w.Out.Write(f.CostCents);
                w.Out.Write(f.RidersToday);
                w.Out.Write(f.RidersYesterday);
                w.Out.Write(f.FaresToday);
                w.Out.Write(f.FaresYesterday);
                w.Out.Write(f.CostToday);
                w.Out.Write(f.CostYesterday);
                w.Out.Write(f.Colour);
                int points = em.HasBuffer<FunicularTrackPoint>(e) ? em.GetBuffer<FunicularTrackPoint>(e, true).Length : 0;
                w.Out.Write(points);
                for (int k = 0; k < points; k++)
                {
                    float2 p = em.GetBuffer<FunicularTrackPoint>(e, true)[k].Point;
                    w.Out.Write(p.x);
                    w.Out.Write(p.y);
                }

                int grades = em.HasBuffer<FunicularGradePoint>(e) ? em.GetBuffer<FunicularGradePoint>(e, true).Length : 0;
                w.Out.Write(grades);
                for (int k = 0; k < grades; k++)
                {
                    FunicularGradePoint g = em.GetBuffer<FunicularGradePoint>(e, true)[k];
                    w.Out.Write(g.S);
                    w.Out.Write(g.Y);
                }

                Underground.LineTunnels.Write(w, e);
                LineBridges.Write(w, e);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                em.AddComponentData(e, new Funicular
                {
                    Type = new FixedString64Bytes(r.In.ReadString()),
                    Number = r.In.ReadInt32(),
                    Bottom = r.ReadFloat3(),
                    Top = r.ReadFloat3(),
                    LengthM = r.In.ReadSingle(),
                    RiseM = r.In.ReadSingle(),
                    SteepestPct = r.In.ReadSingle(),
                    OpenedTick = r.In.ReadUInt64(),
                    CostCents = r.In.ReadInt64(),
                    RidersToday = r.In.ReadInt32(),
                    RidersYesterday = r.In.ReadInt32(),
                    FaresToday = r.In.ReadInt64(),
                    FaresYesterday = r.In.ReadInt64(),
                    CostToday = r.In.ReadInt64(),
                    CostYesterday = r.In.ReadInt64(),
                    // Object initialisers run in order: read after the day's figures.
                    Colour = r.Version >= 2 ? r.In.ReadInt32() : 0,
                });
                int points = r.Version >= 3 ? r.In.ReadInt32() : 0;
                if (points > 0)
                {
                    DynamicBuffer<FunicularTrackPoint> track = em.AddBuffer<FunicularTrackPoint>(e);
                    for (int k = 0; k < points; k++)
                    {
                        track.Add(new FunicularTrackPoint { Point = new float2(r.In.ReadSingle(), r.In.ReadSingle()) });
                    }
                }

                if (r.Version < 4) continue;
                int grades = r.In.ReadInt32();
                if (grades > 0)
                {
                    DynamicBuffer<FunicularGradePoint> buffer = em.AddBuffer<FunicularGradePoint>(e);
                    for (int k = 0; k < grades; k++) buffer.Add(new FunicularGradePoint { S = r.In.ReadSingle(), Y = r.In.ReadSingle() });
                }

                Underground.LineTunnels.Read(r, e);
                if (r.Version >= 5) LineBridges.Read(r, e);
            }

            Underground.LineTunnels.Loaded();
            LineBridges.Touch();
            FunicularLines.Version++;
            r.EntityManager.World.GetExistingSystemManaged<FunicularSystem>()?.Invalidate();
        }
    }
}
