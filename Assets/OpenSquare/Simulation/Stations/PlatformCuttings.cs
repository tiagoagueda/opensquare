using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// One sample of the ground a platform's cutting changed (#1536), as <see cref="GroundSample"/>, with the build that
    /// changed it: 0 the platform drawn, else its resize (<see cref="PlatformResize.Step"/>). Kept while the build can be undone.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct PlatformCutSample : IBufferElementData
    {
        public int Step;
        public GroundSample Ground;
    }

    /// <summary>
    /// The ground platforms' cuttings dug (#1536), kept sample by sample so undoing the platform puts it back
    /// (<see cref="PutBack"/>), and forgotten when no build of the platform can be undone any more.
    /// </summary>
    public static class PlatformCuttings
    {
        /// <summary>How long after a build its ground is kept, calendar ms: at least the longest an undo is taken (a minute at the fastest speed and pace, twice over).</summary>
        public const long KeptMs = (long)(UndoHistory<int>.WindowSeconds * SimConstants.TicksPerSecond * 16 * 2) * GameCalendar.MsPerTickPerDayOfPace * (long)CalendarPace.QuarterPerHour;

        /// <summary>The number of a platform's next resize: past every one noted or still holding ground.</summary>
        public static int NextStep(EntityManager em, Entity platform)
        {
            int last = 0;
            if (em.HasBuffer<PlatformResize>(platform))
            {
                foreach (PlatformResize r in em.GetBuffer<PlatformResize>(platform, true)) last = math.max(last, r.Step);
            }

            if (em.HasBuffer<PlatformCutSample>(platform))
            {
                foreach (PlatformCutSample s in em.GetBuffer<PlatformCutSample>(platform, true)) last = math.max(last, s.Step);
            }

            return last + 1;
        }

        /// <summary>Keeps what a cutting changed on its platform.</summary>
        public static void Keep(EntityManager em, Entity platform, int step, GroundRecord record)
        {
            Forget(em);
            if (record == null || record.Samples.Count == 0) return;
            DynamicBuffer<PlatformCutSample> kept = em.HasBuffer<PlatformCutSample>(platform) ? em.GetBuffer<PlatformCutSample>(platform) : em.AddBuffer<PlatformCutSample>(platform);
            foreach (GroundSample s in record.Samples) kept.Add(new PlatformCutSample { Step = step, Ground = s });
        }

        /// <summary>
        /// Puts back the ground the platform's cuttings dug from build <paramref name="from"/> on, the newest first: 0 for
        /// all of it (the drawing undone), a resize's number for that one with <paramref name="only"/>.
        /// </summary>
        public static void PutBack(EntityManager em, Entity platform, int from, bool only = false)
        {
            if (!em.HasBuffer<PlatformCutSample>(platform)) return;
            var steps = new SortedDictionary<int, GroundRecord>();
            DynamicBuffer<PlatformCutSample> kept = em.GetBuffer<PlatformCutSample>(platform);
            var left = new List<PlatformCutSample>();
            foreach (PlatformCutSample s in kept)
            {
                if (s.Step < from || only && s.Step != from)
                {
                    left.Add(s);
                    continue;
                }

                if (!steps.TryGetValue(s.Step, out GroundRecord record)) steps.Add(s.Step, record = new GroundRecord());
                record.Samples.Add(s.Ground);
            }

            kept.Clear();
            foreach (PlatformCutSample s in left) kept.Add(s);
            if (!MapSession.HasMap) return;
            var newestFirst = new List<GroundRecord>(steps.Values);
            newestFirst.Reverse();
            foreach (GroundRecord record in newestFirst) MapSession.Current.PutBack(record);
        }

        /// <summary>Whether a build of the platform may still be undone at <paramref name="nowMs"/>.</summary>
        public static bool Recent(EntityManager em, Entity platform, long nowMs)
        {
            long last = em.HasComponent<NetworkBuilt>(platform) ? em.GetComponentData<NetworkBuilt>(platform).CalendarMs : BuildRecords.Unknown;
            if (em.HasBuffer<PlatformResize>(platform))
            {
                foreach (PlatformResize r in em.GetBuffer<PlatformResize>(platform, true)) last = math.max(last, r.CalendarMs);
            }

            return last != BuildRecords.Unknown && nowMs - last <= KeptMs;
        }

        /// <summary>Drops the ground of the platforms whose builds can no longer be undone.</summary>
        static void Forget(EntityManager em)
        {
            long now = PlatformBuilds.CalendarMs(em);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlatformCutSample>());
            using NativeArray<Entity> platforms = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in platforms)
            {
                if (!Recent(em, p, now)) em.RemoveComponent<PlatformCutSample>(p);
            }
        }
    }

    /// <summary>
    /// What undoing a platform's last builds needs, in the save (#1536): block <c>platforms.undo</c> of each platform record,
    /// written only while a build of it can still be undone, so a player who joins within the minute undoes the same as
    /// everyone else. Version 1: when it was drawn and what was paid (<see cref="NetworkBuilt"/>), its resizes (<see cref="PlatformResize"/>: calendar ms, cents, from, to, width, end
    /// width, number, then what carried it), then the ground its cuttings changed (<see cref="PlatformCutSample"/>:
    /// build number, grid, the cell's spacing before, sample x and z, height before and after).
    /// </summary>
    [StationSaveBlock]
    public sealed class PlatformUndoBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.Platform;
        public override string Key => "platforms.undo";
        public override int Version => 1;

        public override bool Has(EntityManager em, Entity entity) => PlatformCuttings.Recent(em, entity, PlatformBuilds.CalendarMs(em));

        public override void Write(SaveWriter w, Entity entity)
        {
            EntityManager em = w.EntityManager;
            NetworkBuilt.Write(w.Out, em, entity);
            int resizes = em.HasBuffer<PlatformResize>(entity) ? em.GetBuffer<PlatformResize>(entity, true).Length : 0;
            w.Out.Write(resizes);
            for (int i = 0; i < resizes; i++)
            {
                PlatformResize r = em.GetBuffer<PlatformResize>(entity, true)[i];
                w.Out.Write(r.CalendarMs);
                w.Out.Write(r.PaidCents);
                w.Out.Write(r.From);
                w.Out.Write(r.To);
                w.Out.Write(r.Width);
                w.Out.Write(r.EndWidth);
                w.Out.Write(r.Step);
                w.Out.Write(r.Carried);
                w.Out.Write((byte)r.Structure.Carrier);
                w.Out.Write(r.Structure.CostCents);
                w.Out.Write(r.Structure.AreaM2);
                w.Out.Write(r.Structure.VolumeM3);
            }

            int samples = em.HasBuffer<PlatformCutSample>(entity) ? em.GetBuffer<PlatformCutSample>(entity, true).Length : 0;
            w.Out.Write(samples);
            for (int i = 0; i < samples; i++)
            {
                PlatformCutSample s = em.GetBuffer<PlatformCutSample>(entity, true)[i];
                w.Out.Write(s.Step);
                w.Out.Write((byte)s.Ground.Grid);
                w.Out.Write((byte)s.Ground.Spacing);
                w.Out.Write(s.Ground.X);
                w.Out.Write(s.Ground.Z);
                w.Out.Write(s.Ground.Before);
                w.Out.Write(s.Ground.After);
            }
        }

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            NetworkBuilt.Read(r.In, em, entity);
            int resizes = r.ReadCount(8 * 2 + 4 * 4 + 4 + 1 + 1 + 8 + 4 * 2, 1 << 16, "a platform's reshapes");
            DynamicBuffer<PlatformResize> list = em.HasBuffer<PlatformResize>(entity) ? em.GetBuffer<PlatformResize>(entity) : em.AddBuffer<PlatformResize>(entity);
            list.Clear();
            for (int i = 0; i < resizes; i++)
            {
                list.Add(new PlatformResize
                {
                    CalendarMs = r.In.ReadInt64(),
                    PaidCents = r.In.ReadInt64(),
                    From = r.In.ReadSingle(),
                    To = r.In.ReadSingle(),
                    Width = r.In.ReadSingle(),
                    EndWidth = r.In.ReadSingle(),
                    Step = r.In.ReadInt32(),
                    Carried = r.In.ReadBoolean(),
                    Structure = new PlatformStructure
                    {
                        Carrier = (Core.Transit.PlatformCarrier)r.In.ReadByte(),
                        CostCents = r.In.ReadInt64(),
                        AreaM2 = r.In.ReadSingle(),
                        VolumeM3 = r.In.ReadSingle(),
                    },
                });
            }

            int samples = r.ReadCount(4 + 1 + 1 + 4 * 4, 1 << 24, "a cutting's ground");
            if (samples <= 0) return;
            DynamicBuffer<PlatformCutSample> kept = em.HasBuffer<PlatformCutSample>(entity) ? em.GetBuffer<PlatformCutSample>(entity) : em.AddBuffer<PlatformCutSample>(entity);
            kept.Clear();
            for (int i = 0; i < samples; i++)
            {
                var sample = new PlatformCutSample
                {
                    Step = r.In.ReadInt32(),
                    Ground = new GroundSample
                    {
                        Grid = r.In.ReadByte(),
                        Spacing = r.In.ReadByte(),
                        X = r.In.ReadInt32(),
                        Z = r.In.ReadInt32(),
                        Before = r.In.ReadSingle(),
                        After = r.In.ReadSingle(),
                    },
                };
                int grid = sample.Ground.Grid;
                int cell = sample.Ground.Spacing;
                if ((grid == 0 || TerrainDetail.IsSpacing(grid)) && (cell == 0 || TerrainDetail.IsSpacing(cell)) && math.isfinite(sample.Ground.Before) && math.isfinite(sample.Ground.After)) kept.Add(sample);
            }
        }
    }
}
