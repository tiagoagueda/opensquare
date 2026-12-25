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
    /// changed it: numbered over every platform in the order they were built (<see cref="PlatformCuttings.NextStep"/>, #1645), a
    /// resize's being <see cref="PlatformResize.Step"/>. Kept while the build can be undone.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct PlatformCutSample : IBufferElementData
    {
        public int Step;
        public GroundSample Ground;
    }

    /// <summary>
    /// The ground platforms' cuttings dug (#1536), kept sample by sample so undoing the platform puts it back
    /// (<see cref="PutBack"/>), and forgotten when no build of the platform can be undone any more: its cutting is then there
    /// for good, and a later one over it goes back to it.
    /// </summary>
    public static class PlatformCuttings
    {
        /// <summary>How long after a build its ground is kept, calendar ms: at least the longest an undo is taken (a minute at the fastest speed and pace, twice over).</summary>
        public const long KeptMs = (long)(UndoHistory<int>.WindowSeconds * SimConstants.TicksPerSecond * 16 * 2) * GameCalendar.MsPerTickPerDayOfPace * (long)CalendarPace.QuarterPerHour;

        /// <summary>
        /// The number of the next build that may dig: past every one noted or still holding ground on any platform, so the
        /// numbers give the order the cuttings were dug in (#1645; the calendar does not: it stands still while paused).
        /// </summary>
        public static int NextStep(EntityManager em)
        {
            Forget(em);
            int last = 0;
            using EntityQuery resized = em.CreateEntityQuery(ComponentType.ReadOnly<PlatformResize>());
            using NativeArray<Entity> resizes = resized.ToEntityArray(Allocator.Temp);
            foreach (Entity p in resizes)
            {
                foreach (PlatformResize r in em.GetBuffer<PlatformResize>(p, true)) last = math.max(last, r.Step);
            }

            using EntityQuery cut = em.CreateEntityQuery(ComponentType.ReadOnly<PlatformCutSample>());
            using NativeArray<Entity> cuttings = cut.ToEntityArray(Allocator.Temp);
            foreach (Entity p in cuttings)
            {
                foreach (PlatformCutSample s in em.GetBuffer<PlatformCutSample>(p, true)) last = math.max(last, s.Step);
            }

            return last + 1;
        }

        /// <summary>Keeps what a cutting changed on its platform, under the number of its resize, or the next one (<paramref name="step"/> 0: the platform drawn).</summary>
        public static void Keep(EntityManager em, Entity platform, int step, GroundRecord record)
        {
            if (step == 0) step = NextStep(em);
            Forget(em);
            if (record == null || record.Samples.Count == 0) return;
            DynamicBuffer<PlatformCutSample> kept = em.HasBuffer<PlatformCutSample>(platform) ? em.GetBuffer<PlatformCutSample>(platform) : em.AddBuffer<PlatformCutSample>(platform);
            foreach (GroundSample s in record.Samples) kept.Add(new PlatformCutSample { Step = step, Ground = s });
        }

        /// <summary>
        /// Puts back the ground the platform's cuttings dug from build <paramref name="from"/> on, the newest first: 0 for
        /// all of it (the drawing undone), a resize's number for that one with <paramref name="only"/>. The cuttings dug
        /// over them since then go back to what these found, on this platform or another (#1645, <see cref="GroundRecord.PutBack"/>).
        /// </summary>
        public static void PutBack(EntityManager em, Entity platform, int from, bool only = false)
        {
            if (!em.HasBuffer<PlatformCutSample>(platform) || !MapSession.HasMap) return;
            List<(int step, ulong id, Entity platform, GroundRecord record)> standing = Standing(em, platform);
            for (int n = standing.Count - 1; n >= 0; n--)
            {
                if (standing[n].platform != platform || standing[n].step < from || only && standing[n].step != from) continue;
                GroundRecord gone = standing[n].record;
                standing.RemoveAt(n);
                List<GroundRecord> records = standing.ConvertAll(s => s.record);
                MapSession.Current.PutBack(gone, records.GetRange(n, records.Count - n), records.GetRange(0, n));
            }

            // What the others hold now, each platform's in the order it was dug.
            var rewritten = new HashSet<Entity> { platform };
            foreach ((int _, ulong _, Entity p, GroundRecord record) in standing)
            {
                if (record.Took) rewritten.Add(p);
            }

            foreach (Entity p in rewritten) em.GetBuffer<PlatformCutSample>(p).Clear();
            foreach ((int step, ulong _, Entity p, GroundRecord record) in standing)
            {
                if (!rewritten.Contains(p)) continue;
                DynamicBuffer<PlatformCutSample> buffer = em.GetBuffer<PlatformCutSample>(p);
                foreach (GroundSample s in record.Samples) buffer.Add(new PlatformCutSample { Step = step, Ground = s });
            }
        }

        /// <summary>
        /// The ground <paramref name="platform"/> holds and that of the others whose builds can still be undone (what a save
        /// has, so a machine that joined since goes by the same), in the order they were dug, then by persistent id.
        /// </summary>
        static List<(int step, ulong id, Entity platform, GroundRecord record)> Standing(EntityManager em, Entity platform)
        {
            long now = PlatformBuilds.CalendarMs(em);
            var all = new List<(int step, ulong id, Entity platform, GroundRecord record)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlatformCutSample>());
            using NativeArray<Entity> platforms = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in platforms)
            {
                if (p != platform && !Recent(em, p, now)) continue;
                var steps = new SortedDictionary<int, GroundRecord>();
                foreach (PlatformCutSample s in em.GetBuffer<PlatformCutSample>(p, true))
                {
                    if (!steps.TryGetValue(s.Step, out GroundRecord record)) steps.Add(s.Step, record = new GroundRecord());
                    record.Samples.Add(s.Ground);
                }

                foreach (KeyValuePair<int, GroundRecord> step in steps) all.Add((step.Key, PersistentIds.Of(em, p), p, step.Value));
            }

            all.Sort((a, b) => a.step != b.step ? a.step.CompareTo(b.step) : a.id.CompareTo(b.id));
            return all;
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
