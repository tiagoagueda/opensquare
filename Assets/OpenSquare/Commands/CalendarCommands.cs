using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Changes how fast the calendar runs (1 hour of play = 1 day, 1 week or
    /// 1 month). A command rather than a setting written directly, because the
    /// pace changes simulation results and must replay the same.
    /// </summary>
    public sealed class SetCalendarPaceCommand : ISimCommand
    {
        public readonly CalendarPace Pace;

        public SetCalendarPaceCommand(CalendarPace pace)
        {
            Pace = pace;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!GameCalendar.IsValid(Pace))
            {
                return;
            }

            using EntityQuery query = entityManager.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingletonEntity<SimClock>(out Entity entity))
            {
                return;
            }

            SimClock clock = entityManager.GetComponentData<SimClock>(entity);
            clock.Pace = Pace;
            entityManager.SetComponentData(entity, clock);
        }
    }

    /// <summary>
    /// Changes the simulation detail (<see cref="SimClock.Detail"/>, #816):
    /// how many of the pace's trips are made on the streets. A command, like
    /// the pace, because it changes what the simulation does. Trips already
    /// planned keep their weights; the next day's plan takes the new detail.
    /// </summary>
    public sealed class SetSimulationDetailCommand : ISimCommand, IValidatedCommand
    {
        public readonly SimulationDetail Detail;

        public SetSimulationDetailCommand(SimulationDetail detail)
        {
            Detail = detail;
        }

        public string Validate() => SimulationDetails.IsValid(Detail) ? null : $"simulation detail {(byte)Detail} is not known";

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!SimulationDetails.IsValid(Detail))
            {
                return;
            }

            using EntityQuery query = entityManager.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingletonEntity<SimClock>(out Entity entity))
            {
                return;
            }

            SimClock clock = entityManager.GetComponentData<SimClock>(entity);
            clock.Detail = Detail;
            entityManager.SetComponentData(entity, clock);
        }
    }

    /// <summary>
    /// Changes how long building takes (<see cref="GameSetup.ConstructionSpeed"/>,
    /// #714) from the pause menu. What is being built takes the new speed too:
    /// the share done stays and what is left gets shorter or longer
    /// (permits and private sites, demolitions, new and rebuilt roads,
    /// tunnels, those of funiculars, monorails and canals with the works on their entrances and lines, dams, airports,
    /// canal bridges, and a bridge made wider, replaced, taken down
    /// or given lines; not repairs or maintenance). Only saved
    /// times change, by integer arithmetic, so every machine and every replay
    /// ends the same.
    /// </summary>
    public sealed class SetConstructionSpeedCommand : ISimCommand, IValidatedCommand
    {
        public readonly ConstructionSpeed Speed;

        public SetConstructionSpeedCommand(ConstructionSpeed speed)
        {
            Speed = speed;
        }

        public string Validate() => ConstructionSpeeds.IsValid(Speed) ? null : $"construction speed {(byte)Speed} is not known";

        public void Apply(EntityManager entityManager, ulong tick)
        {
            GameSetup setup = GameSetup.Current;
            ConstructionSpeed from = setup.ConstructionSpeed;
            if (!ConstructionSpeeds.IsValid(Speed) || Speed == from)
            {
                return;
            }

            setup.ConstructionSpeed = Speed;
            using EntityQuery clockQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (clockQuery.TryGetSingleton(out SimClock clock))
            {
                Reschedule(entityManager, clock, from, Speed);
            }
        }

        static void Reschedule(EntityManager em, in SimClock clock, ConstructionSpeed from, ConstructionSpeed to)
        {
            long now = clock.CalendarMs;

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<UnderConstruction>()))
            using (NativeArray<Entity> sites = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in sites)
                {
                    UnderConstruction s = em.GetComponentData<UnderConstruction>(e);
                    if (s.EndMs <= now) continue;
                    s.StartMs = ConstructionSpeeds.Rescale(s.StartMs, now, from, to);
                    s.EndMs = ConstructionSpeeds.Rescale(s.EndMs, now, from, to);
                    em.SetComponentData(e, s);
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<UnderDemolition>()))
            using (NativeArray<Entity> sites = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in sites)
                {
                    UnderDemolition d = em.GetComponentData<UnderDemolition>(e);
                    if (d.EndMs <= now) continue;
                    d.StartMs = ConstructionSpeeds.Rescale(d.StartMs, now, from, to);
                    d.EndMs = ConstructionSpeeds.Rescale(d.EndMs, now, from, to);
                    em.SetComponentData(e, d);
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<RoadWorks>()))
            using (NativeArray<Entity> roads = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in roads)
                {
                    RoadWorks works = em.GetComponentData<RoadWorks>(e);
                    // A tunnel being widened too: its days were taken at that speed when it was ordered, and it gives its kind to a rebuild it joins (#1758).
                    if (!Core.Roads.RoadWorksRules.Builds(works.Kind) && !works.Widened) continue;
                    if (works.EndMs <= now) continue;
                    // RoadWorksSystem moves a phased road on to its other half, and rebuilds the lanes, on its next check.
                    ConstructionSpeeds.Rescale(ref works.StartMs, ref works.Days, now, from, to);
                    // Night works that joined them: the time up to which the works close the road all day moves with them (#1745).
                    if (works.DayUntilMs > now) works.DayUntilMs = ConstructionSpeeds.Rescale(works.DayUntilMs, now, from, to);
                    if (works.Before.Days > 0 && Core.Roads.RoadWorksRules.Builds(works.Before.Kind)) ConstructionSpeeds.Rescale(ref works.Before.StartMs, ref works.Before.Days, now, from, to);
                    em.SetComponentData(e, works);
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<RoadTunnel>()))
            using (NativeArray<Entity> tunnels = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in tunnels)
                {
                    RoadTunnel t = em.GetComponentData<RoadTunnel>(e);
                    if (!t.UnderConstruction || TunnelConstructionSystem.EndMs(t) <= now) continue;
                    ConstructionSpeeds.Rescale(ref t.WorksStartMs, ref t.WorksDays, now, from, to);
                    em.SetComponentData(e, t);
                }
            }

            bool canals = false;
            foreach ((Entity e, CanalBridge found) in CanalBridgeLines.All(em)) // #1765
            {
                CanalBridge b = found;
                if (b.WorksDays <= 0 || b.WorksEndMs <= now) continue;
                ConstructionSpeeds.Rescale(ref b.WorksStartMs, ref b.WorksDays, now, from, to);
                em.SetComponentData(e, b);
                canals = true;
            }

            if (canals) CanalBridgeLines.Touch();
            LineTunnels.Reschedule(em, now, from, to); // #1679, #1763

            DamWorks dams = DamSession.Current;
            if (dams != null)
            {
                foreach (Dam dam in dams.Dams)
                {
                    dam.Reschedule(now, from, to);
                }
            }

            AirportSystem airports = AirportSystem.Of(em.World);
            if (airports != null)
            {
                foreach (Core.Air.Airport airport in airports.Book.All)
                {
                    airport.Reschedule(clock.DayNumber, from, to);
                }
            }
        }
    }
}
