using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>One player's stroke of the terraform brush: who, its latest step's tick, and how many parts it has moved (<see cref="RelayedPart"/>).</summary>
    public struct RelayStroke : IBufferElementData
    {
        public int Issuer;
        public ulong Tick;
        public int Parts;
    }

    /// <summary>A stretch of road or a pole a stroke moved (<see cref="RelayWork"/>), stroke after stroke.</summary>
    [InternalBufferCapacity(0)]
    public struct RelayedPart : IBufferElementData
    {
        public ulong Thing;
        public int Part, Parts;
        public float MovedM;
    }

    /// <summary>
    /// What each player's brush has relaid while the button is held (issue
    /// #1808), so that no metre is paid twice in a stroke. A stroke is a
    /// player's steps with less than <see cref="GapTicks"/> between them; the
    /// tool makes ten a second. Every machine works it out from the commands,
    /// and it is saved while a stroke lasts, so one who joins charges the same.
    /// </summary>
    public static class RelayStrokes
    {
        /// <summary>A longer pause than this ends a stroke: two seconds.</summary>
        public const ulong GapTicks = 2 * SimConstants.TicksPerSecond;

        /// <summary>What a player's stroke moved until now; nothing when the next step begins a new one.</summary>
        public static RelayWork Of(EntityManager em, int issuer, ulong tick)
        {
            foreach ((int who, ulong at, RelayWork work) in All(em))
            {
                if (who == issuer && Lasts(at, tick)) return work;
            }

            return new RelayWork();
        }

        /// <summary>A step was made: keeps what the stroke moved, and forgets the strokes that ended.</summary>
        public static void Keep(EntityManager em, int issuer, ulong tick, RelayWork work)
        {
            List<(int, ulong, RelayWork)> strokes = All(em);
            strokes.RemoveAll(s => s.Item1 == issuer || !Lasts(s.Item2, tick));
            strokes.Add((issuer, tick, work));
            strokes.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            Set(em, strokes);
        }

        public static bool Lasts(ulong at, ulong tick) => tick < at || tick - at <= GapTicks;

        /// <summary>The strokes kept, by player.</summary>
        public static List<(int issuer, ulong tick, RelayWork work)> All(EntityManager em)
        {
            var strokes = new List<(int, ulong, RelayWork)>();
            if (!TryEntity(em, out Entity e)) return strokes;
            DynamicBuffer<RelayedPart> parts = em.GetBuffer<RelayedPart>(e, true);
            int next = 0;
            foreach (RelayStroke s in em.GetBuffer<RelayStroke>(e, true))
            {
                var work = new RelayWork();
                for (int k = 0; k < s.Parts; k++, next++) work.Set(parts[next].Thing, parts[next].Part, parts[next].Parts, parts[next].MovedM);
                strokes.Add((s.Issuer, s.Tick, work));
            }

            return strokes;
        }

        internal static void Set(EntityManager em, List<(int issuer, ulong tick, RelayWork work)> strokes)
        {
            if (!TryEntity(em, out Entity e))
            {
                if (strokes.Count == 0) return;
                e = em.CreateEntity(typeof(RelayStroke), typeof(RelayedPart));
            }

            DynamicBuffer<RelayStroke> heads = em.GetBuffer<RelayStroke>(e);
            DynamicBuffer<RelayedPart> parts = em.GetBuffer<RelayedPart>(e);
            heads.Clear();
            parts.Clear();
            foreach ((int issuer, ulong tick, RelayWork work) in strokes)
            {
                int before = parts.Length;
                foreach ((ulong thing, int part, int of, float moved) in work.All()) parts.Add(new RelayedPart { Thing = thing, Part = part, Parts = of, MovedM = moved });
                heads.Add(new RelayStroke { Issuer = issuer, Tick = tick, Parts = parts.Length - before });
            }
        }

        static bool TryEntity(EntityManager em, out Entity e)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RelayStroke>());
            e = q.IsEmpty ? Entity.Null : q.GetSingletonEntity();
            return e != Entity.Null;
        }
    }

    /// <summary>Saves the strokes of the terraform brush that are under way (issue #1808, <see cref="RelayStrokes"/>); a save with none has no such section.</summary>
    [SaveSection]
    public sealed class RelayStrokesSaveSection : SaveSection
    {
        public override string Id => "terrain.relay-strokes";
        public override int Version => 1;
        public override bool LeftOutWhenEmpty => true;

        public override void Write(SaveWriter w)
        {
            List<(int issuer, ulong tick, RelayWork work)> strokes = RelayStrokes.All(w.EntityManager);
            using (EntityQuery q = w.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (q.TryGetSingleton(out SimClock clock)) strokes.RemoveAll(s => !RelayStrokes.Lasts(s.tick, clock.Tick));
            }

            if (strokes.Count == 0) return;
            w.Out.Write(strokes.Count);
            foreach ((int issuer, ulong tick, RelayWork work) in strokes)
            {
                var parts = new List<(ulong thing, int part, int parts, float moved)>(work.All());
                w.Out.Write(issuer);
                w.Out.Write(tick);
                w.Out.Write(parts.Count);
                foreach ((ulong thing, int part, int of, float moved) in parts)
                {
                    w.Out.Write(thing);
                    w.Out.Write(part);
                    w.Out.Write(of);
                    w.Out.Write(moved);
                }
            }
        }

        public override void Read(SaveReader r)
        {
            var strokes = new List<(int, ulong, RelayWork)>();
            int n = r.ReadCount(4 + 8 + 4, 1024, "strokes of the terraform brush");
            for (int i = 0; i < n; i++)
            {
                int issuer = r.In.ReadInt32();
                ulong tick = r.In.ReadUInt64();
                var work = new RelayWork();
                int parts = r.ReadCount(8 + 4 + 4 + 4, 1 << 22, "a stroke's roads and poles");
                for (int k = 0; k < parts; k++) work.Set(r.In.ReadUInt64(), r.In.ReadInt32(), r.In.ReadInt32(), r.In.ReadSingle());
                strokes.Add((issuer, tick, work));
            }

            RelayStrokes.Set(r.EntityManager, strokes);
        }

        public override void ReadMissing(SaveReader r) => RelayStrokes.Set(r.EntityManager, new List<(int, ulong, RelayWork)>());
    }
}
