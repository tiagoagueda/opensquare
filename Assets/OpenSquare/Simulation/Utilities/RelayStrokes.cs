using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>One player's stroke of the terraform brush: who, which of theirs and its steps so far, and how many parts it has moved (<see cref="RelayedPart"/>).</summary>
    public struct RelayStroke : IBufferElementData
    {
        public int Issuer;
        public StrokeCount Count;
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
    /// player's steps with one number (<c>TerraformCommand.Stroke</c>,
    /// <see cref="StrokeCount"/>). Only a player's latest is kept, and none for
    /// ever. Every machine works it out from the commands, and it is saved, so
    /// one who joins charges the same.
    /// </summary>
    public static class RelayStrokes
    {
        /// <summary>What a player's stroke moved until now; nothing when the next step begins a new one, and always for a step without a number (0).</summary>
        public static RelayWork Of(EntityManager em, int issuer, int number, ulong tick)
        {
            if (number > 0)
            {
                foreach ((RelayStroke stroke, RelayWork work) in All(em))
                {
                    if (stroke.Issuer == issuer && stroke.Count.GoesOn(number, tick)) return work;
                }
            }

            return new RelayWork();
        }

        /// <summary>A step was made: keeps what the stroke moved, and forgets the player's others and the strokes that are over.</summary>
        public static void Keep(EntityManager em, int issuer, int number, ulong tick, RelayWork work)
        {
            if (number <= 0) return;
            List<(RelayStroke stroke, RelayWork work)> strokes = All(em);
            StrokeCount count = default;
            foreach ((RelayStroke stroke, RelayWork _) in strokes)
            {
                if (stroke.Issuer == issuer) count = stroke.Count;
            }

            strokes.RemoveAll(s => s.stroke.Issuer == issuer || !s.stroke.Count.Lasts(tick));
            strokes.Add((new RelayStroke { Issuer = issuer, Count = count.With(number, tick) }, work));
            strokes.Sort((a, b) => a.stroke.Issuer.CompareTo(b.stroke.Issuer));
            Set(em, strokes);
        }

        /// <summary>The number for a player's next stroke: after their last one here, and after <paramref name="last"/>, whose steps may still be on their way.</summary>
        public static int Next(EntityManager em, int issuer, int last)
        {
            foreach ((RelayStroke stroke, RelayWork _) in All(em))
            {
                if (stroke.Issuer == issuer) last = System.Math.Max(last, stroke.Count.Number);
            }

            return StrokeCount.After(last);
        }

        /// <summary>The strokes kept, by player.</summary>
        public static List<(RelayStroke stroke, RelayWork work)> All(EntityManager em)
        {
            var strokes = new List<(RelayStroke, RelayWork)>();
            if (!TryEntity(em, out Entity e)) return strokes;
            DynamicBuffer<RelayedPart> parts = em.GetBuffer<RelayedPart>(e, true);
            int next = 0;
            foreach (RelayStroke s in em.GetBuffer<RelayStroke>(e, true))
            {
                var work = new RelayWork();
                for (int k = 0; k < s.Parts; k++, next++) work.Set(parts[next].Thing, parts[next].Part, parts[next].Parts, parts[next].MovedM);
                strokes.Add((s, work));
            }

            return strokes;
        }

        internal static void Set(EntityManager em, List<(RelayStroke stroke, RelayWork work)> strokes)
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
            foreach ((RelayStroke stroke, RelayWork work) in strokes)
            {
                int before = parts.Length;
                foreach ((ulong thing, int part, int of, float moved) in work.All()) parts.Add(new RelayedPart { Thing = thing, Part = part, Parts = of, MovedM = moved });
                RelayStroke head = stroke;
                head.Parts = parts.Length - before;
                heads.Add(head);
            }
        }

        static bool TryEntity(EntityManager em, out Entity e)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RelayStroke>());
            e = q.IsEmpty ? Entity.Null : q.GetSingletonEntity();
            return e != Entity.Null;
        }
    }

    /// <summary>Saves each player's latest stroke of the terraform brush (issue #1808, <see cref="RelayStrokes"/>); a save with none has no such section.
    /// Version 1 had no numbers: its strokes ended two seconds after their last step, so they are over.</summary>
    [SaveSection]
    public sealed class RelayStrokesSaveSection : SaveSection
    {
        public override string Id => "terrain.relay-strokes";
        public override int Version => 2;
        public override bool LeftOutWhenEmpty => true;

        public override void Write(SaveWriter w)
        {
            List<(RelayStroke stroke, RelayWork work)> strokes = RelayStrokes.All(w.EntityManager);
            using (EntityQuery q = w.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (q.TryGetSingleton(out SimClock clock)) strokes.RemoveAll(s => !s.stroke.Count.Lasts(clock.Tick));
            }

            if (strokes.Count == 0) return;
            w.Out.Write(strokes.Count);
            foreach ((RelayStroke stroke, RelayWork work) in strokes)
            {
                var parts = new List<(ulong thing, int part, int parts, float moved)>(work.All());
                w.Out.Write(stroke.Issuer);
                w.Out.Write(stroke.Count.Number);
                w.Out.Write(stroke.Count.Began);
                w.Out.Write(stroke.Count.Steps);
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
            var strokes = new List<(RelayStroke, RelayWork)>();
            bool numbered = r.Version >= 2;
            int n = r.ReadCount(numbered ? 4 + 4 + 8 + 4 + 4 : 4 + 8 + 4, 1024, "strokes of the terraform brush");
            for (int i = 0; i < n; i++)
            {
                var stroke = new RelayStroke { Issuer = r.In.ReadInt32() };
                if (numbered) stroke.Count.Number = r.In.ReadInt32();
                stroke.Count.Began = r.In.ReadUInt64();
                if (numbered) stroke.Count.Steps = r.In.ReadInt32();
                var work = new RelayWork();
                int parts = r.ReadCount(8 + 4 + 4 + 4, 1 << 22, "a stroke's roads and poles");
                for (int k = 0; k < parts; k++) work.Set(r.In.ReadUInt64(), r.In.ReadInt32(), r.In.ReadInt32(), r.In.ReadSingle());
                if (stroke.Count.Number > 0) strokes.Add((stroke, work));
            }

            RelayStrokes.Set(r.EntityManager, strokes);
        }

        public override void ReadMissing(SaveReader r) => RelayStrokes.Set(r.EntityManager, new List<(RelayStroke, RelayWork)>());
    }
}
