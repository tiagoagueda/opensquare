using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The fare checks of monorail, ferry, cable car and funicular lines in the game (#1554, <see cref="MoverFareChecks"/>):
    /// a <see cref="TransitLineFare"/> on the line's entity, given to a new line (<see cref="SetDefault"/>) and changed by
    /// <c>SetMoverFareCheckCommand</c>. Without one (an older save) a line runs as before: no evasion, no validators. Its
    /// evasion comes off every fare the line collects (a car ferry's crew sells its cars their tickets: those are paid),
    /// and validators on board are in the line's upkeep. Saved by <see cref="MoverFareSaveSection"/>.
    /// </summary>
    public static class MoverFares
    {
        /// <summary>The mode of a line of one of these kinds; null for the others.</summary>
        public static TransitMode? ModeOf(NamedLineKind kind) => kind switch
        {
            NamedLineKind.Monorail => TransitMode.Monorail,
            NamedLineKind.Ferry => TransitMode.Ferry,
            NamedLineKind.CableCar => TransitMode.CableCar,
            NamedLineKind.Funicular => TransitMode.Funicular,
            _ => (TransitMode?)null,
        };

        /// <summary>Whether somebody rides each vehicle to check fares: a ferry's crew, a funicular's brakeman, a monorail's driver; never a cable car's cabin.</summary>
        public static bool Crewed(EntityManager em, Entity line)
        {
            if (em.HasComponent<FerryLine>(line)) return true;
            if (em.HasComponent<Funicular>(line)) return (em.GetComponentData<Funicular>(line).TypeInfo?.CrewPerCar ?? 1) > 0;
            if (em.HasComponent<MonorailLine>(line)) return (MonorailCatalog.Type(em.GetComponentData<MonorailLine>(line).TypeId)?.CrewPerTrain ?? 0) > 0;
            return false;
        }

        /// <summary>A new line's check (<see cref="MoverFareChecks.Default"/>).</summary>
        public static void SetDefault(EntityManager em, Entity line, TransitMode mode)
        {
            bool street = em.HasComponent<Funicular>(line) && em.GetComponentData<Funicular>(line).TypeInfo?.Street == true;
            LineFares.Set(em, line, MoverFareChecks.Default(mode, Crewed(em, line), street));
        }

        /// <summary>Sets a line's check and tells the views and its system. Returns null, or why not (English, marked).</summary>
        public static string SetLineFare(EntityManager em, NamedLineKind kind, int number, in LineFareCheck check)
        {
            Entity line = ModeOf(kind).HasValue ? TransitLineNames.Find(em, kind, number) : Entity.Null;
            if (line == Entity.Null) return Translations.Mark("There is no such line.");
            string why = MoverFareChecks.Refusal(check, Crewed(em, line));
            if (why != null) return why;
            if (LineFares.Set(em, line, check)) TransitLineNames.Touch(em, kind);
            return null;
        }

        /// <summary>The line's evasion, basis points; a monorail's by its stations' own gates and validators where the player put any.</summary>
        public static int EvasionBp(EntityManager em, Entity line)
        {
            LineFareCheck check = LineFares.Get(em, line);
            if (!check.IsSet) return 0;
            List<StopFareEquipment> stations = null;
            if (em.HasBuffer<LineCall>(line))
            {
                var stops = new List<Entity>();
                foreach (LineCall c in em.GetBuffer<LineCall>(line, true)) stops.Add(c.Stop);
                stations = new List<StopFareEquipment>(stops.Count);
                foreach (Entity stop in stops) stations.Add(LineFares.Equipment(em, stop, line));
            }

            return MoverFareChecks.EvasionBp(check, stations);
        }

        /// <summary>What of a fare the line collects, its evasion taken off.</summary>
        public static long Collected(EntityManager em, Entity line, long cents) =>
            em.HasComponent<TransitLineFare>(line) ? FareChecks.Collected(cents, EvasionBp(em, line)) : cents;

        /// <summary>The validators on a line's vehicles a year, cents; 0 checked off board, or for a line of an older save.</summary>
        public static long YearlyCents(EntityManager em, Entity line, TransitMode mode, int vehicles, int cars = 1) =>
            MoverFareChecks.YearlyCents(LineFares.Get(em, line), mode, vehicles, cars);
    }

    /// <summary>
    /// Fare checks of monorail, ferry, cable car and funicular lines (#1554, <see cref="TransitLineFare"/>): each line's
    /// persistent id, its mode and its boarding, a byte each. A save from before it has none: its lines keep today's
    /// behaviour (no evasion, no validators).
    /// </summary>
    [SaveSection]
    public sealed class MoverFareSaveSection : SaveSection
    {
        public override string Id => "transport.mover-fares";
        public override int Version => 1;

        /// <summary>After the cable cars (161), monorails (163), ferries (164) and funiculars (166), whose lines these are.</summary>
        public override int Order => 650;

        static EntityQuery Lines(EntityManager em) => em.CreateEntityQuery(new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<PersistentId>() },
            Any = new[]
            {
                ComponentType.ReadOnly<MonorailLine>(), ComponentType.ReadOnly<FerryLine>(), ComponentType.ReadOnly<CableCarLine>(), ComponentType.ReadOnly<Funicular>(),
            },
        });

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            var lines = new List<(long id, TransitLineFare fare)>();
            using (EntityQuery query = Lines(em))
            using (NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity line in all)
                {
                    if (em.HasComponent<TransitLineFare>(line)) lines.Add(((long)em.GetComponentData<PersistentId>(line).Value, em.GetComponentData<TransitLineFare>(line)));
                }
            }

            lines.Sort((a, b) => a.id.CompareTo(b.id));
            w.Out.Write(lines.Count);
            foreach ((long id, TransitLineFare fare) in lines)
            {
                w.Out.Write(id);
                w.Out.Write(fare.Mode);
                w.Out.Write(fare.Boarding);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8 + 1 + 1, 1 << 20, "fare checks of monorails, ferries, cable cars and funiculars");
            var byId = new Dictionary<long, Entity>();
            using (EntityQuery query = Lines(em))
            using (NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all) byId[(long)em.GetComponentData<PersistentId>(e).Value] = e;
            }

            for (int i = 0; i < count; i++)
            {
                long id = r.In.ReadInt64();
                byte mode = r.In.ReadByte();
                byte boarding = r.In.ReadByte();
                if (byId.TryGetValue(id, out Entity line)) LineFares.Set(em, line, LineFareCheck.FromBytes(mode, boarding));
            }

            MonorailSystem.Of(em.World)?.Invalidate(); // it keeps its lines' evasion, and an earlier section may have asked it for its graph
        }
    }
}
