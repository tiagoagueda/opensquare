using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Zoning
{
    /// <summary>
    /// How well a building's homes are looked after (issue #660,
    /// <see cref="HomeStandards"/>): on every finished building with homes once
    /// it has been looked at. Saved (<see cref="HomeStandardSaveSection"/>).
    /// </summary>
    public struct HomeStandard : IComponentData
    {
        public HomeStandardState State;

        public readonly HomeLevel Level => State.Level;

        /// <summary>The level of a building's homes: bare when nobody has looked yet.</summary>
        public static HomeLevel Of(EntityManager em, Entity e) =>
            e != Entity.Null && em.HasComponent<HomeStandard>(e) ? em.GetComponentData<HomeStandard>(e).Level : HomeLevel.Bare;
    }

    /// <summary>
    /// What the neighbourhoods of a city have, for asking which needs of
    /// <see cref="HomeStandards"/> each building's homes have met (issue #660):
    /// the building's own power, water and drains at the last solve, the
    /// services that serve it, a stop and a shop within a walk, and the crime,
    /// noise and air round it. Built from the city as it is now, for one pass
    /// over the buildings; keep none for longer. Main thread. Making one
    /// brings the service coverage up to date, so the interface asks only when
    /// the city has one (<c>ServiceCoverageState</c>).
    /// </summary>
    public sealed class HomeSurroundings
    {
        readonly EntityManager m_EntityManager;
        readonly HomeServices m_Services;
        readonly NearbyPlaces m_Stops = new NearbyPlaces(HomeStandards.WalkMetres);
        readonly NearbyPlaces m_Shops = new NearbyPlaces(HomeStandards.WalkMetres);

        public HomeSurroundings(EntityManager em)
        {
            m_EntityManager = em;
            m_Services = new HomeServices(ServiceBuildings.Coverage(em));

            IReadOnlyList<Transport.BusService.Line> lines = Transport.TransportSystem.Of(em.World)?.Buses?.Lines;
            if (lines != null)
            {
                foreach (Transport.BusService.Line line in lines)
                {
                    if (line.Freight || line.Suspended) continue;
                    foreach (Transport.BusService.Point stop in line.Round) m_Stops.Add(stop.Position.x, stop.Position.y);
                }
            }

            using EntityQuery query = em.CreateEntityQuery(Finished());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (buildings[i].ShopsArea <= 0f || Neglected(em, entities[i], ruinsOnly: true)) continue;
                float2 at = buildings[i].Footprint.Centre;
                m_Shops.Add(at.x, at.y);
            }
        }

        /// <summary>The finished buildings: not going up, not coming down.</summary>
        public static EntityQueryDesc Finished() => new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PersistentId>() },
            None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
        };

        /// <summary>
        /// Whether a building is in no state to be improved: abandoned, burning or
        /// burnt out, or derelict (with <paramref name="ruinsOnly"/>, a derelict one still counts).
        /// </summary>
        public static bool Neglected(EntityManager em, Entity e, bool ruinsOnly = false)
        {
            if (BuildingFire.StateOf(em, e) == FireState.Burning || BuildingFire.StateOf(em, e) == FireState.BurntOut) return true;
            if (!em.HasComponent<BuildingCondition>(e)) return false;
            BuildingCondition c = em.GetComponentData<BuildingCondition>(e);
            return c.Abandoned || (!ruinsOnly && c.Level == ConditionLevel.Derelict);
        }

        /// <summary>The needs a building's homes have met now.</summary>
        public HomeNeeds MetBy(Entity e, in Building b)
        {
            float2 at = b.Footprint.Centre;
            HomeNeeds met = m_Services.At(at.x, at.y);
            if (m_EntityManager.HasComponent<UtilityService>(e))
            {
                UtilityService u = m_EntityManager.GetComponentData<UtilityService>(e);
                if (u.HasPower) met |= HomeNeeds.Power;
                if (u.HasWater) met |= HomeNeeds.Water;
                if (u.HasSewage) met |= HomeNeeds.Sewage;
            }

            if (m_Stops.Any(at.x, at.y)) met |= HomeNeeds.Transit;
            if (b.ShopsArea > 0f || m_Shops.Any(at.x, at.y)) met |= HomeNeeds.Shops;
            if (People.CrimeSession.At(at.x, at.y) < HomeStandards.SafeBelow) met |= HomeNeeds.Safety;
            if (Traffic.NoiseSession.LevelAt(at.x, at.y) <= HomeStandards.QuietUpTo) met |= HomeNeeds.Quiet;
            if (Air.AirPollutionSession.At(at.x, at.y) <= HomeStandards.CleanAirUpTo) met |= HomeNeeds.CleanAir;
            return met;
        }
    }

    /// <summary>
    /// Homes improve when their needs are met (issue #660; docs/design/LAND.md,
    /// "Home standards"). Once a calendar month, every finished building with
    /// homes, in persistent-id order, is looked at against its surroundings
    /// (<see cref="HomeSurroundings"/>) and moves at most one step up or down
    /// (<see cref="HomeStandards.Step"/>). One never looked at (new, or from an
    /// older save) goes straight to the level it has earned, on the next day.
    /// Nothing happens before the utilities were first solved: nobody knows yet
    /// who has power. Deterministic: one random number per building a month,
    /// from a stream of its own.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(BuildingAgeingSystem))]
    [UpdateAfter(typeof(Utilities.UtilitySystem))]      // a loaded game's first tick has its last solve and its lines back by then,
    [UpdateAfter(typeof(Transport.TransportSystem))]    // or a month begun on that tick would be missed or judged without them
    public partial class HomeStandardSystem : SystemBase
    {
        /// <summary>Random stream id for improving homes. Never reuse it for something else.</summary>
        public const uint Stream = 0x7A0E1660u;

        /// <summary>Lets tests stop homes improving.</summary>
        public static bool Enabled = true;

        /// <summary>Changes whenever a building's level does, so rents, quality and the drawn homes are read again.</summary>
        public static uint Revision { get; private set; }

        /// <summary>Counts of what happened in a pass, for tests.</summary>
        public struct Result
        {
            public int Looked;
            public int New;
            public int Risen;
            public int Fallen;
        }

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!Enabled || !clock.StartedNewDay || Utilities.UtilityStatus.SolvedAtMs == 0) return;
            CompleteDependency();
            Run(EntityManager, clock, newOnly: !clock.StartedNewMonth);
        }

        /// <summary>One month for every finished building with homes; with <paramref name="newOnly"/>, only a first look at those without one.</summary>
        public static Result Run(EntityManager em, in SimClock clock, bool newOnly = false)
        {
            var result = new Result();
            using EntityQuery query = em.CreateEntityQuery(HomeSurroundings.Finished());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            var order = new List<int>(entities.Length);
            for (int i = 0; i < entities.Length; i++)
            {
                if (buildings[i].Homes > 0 && !(newOnly && em.HasComponent<HomeStandard>(entities[i]))) order.Add(i);
            }

            if (order.Count == 0) return result;
            order.Sort((a, b) => ids[a].Value.CompareTo(ids[b].Value));
            var around = new HomeSurroundings(em);
            Random random = SimRandom.ForTick(clock.WorldSeed, Stream, clock.Tick);
            foreach (int i in order)
            {
                float roll = random.NextFloat();
                Entity e = entities[i];
                HomeNeeds met = around.MetBy(e, buildings[i]);
                result.Looked++;
                if (!em.HasComponent<HomeStandard>(e))
                {
                    em.AddComponentData(e, new HomeStandard { State = HomeStandards.First(met) });
                    result.New++;
                    continue;
                }

                HomeStandard now = em.GetComponentData<HomeStandard>(e);
                HomeStandardState next = HomeStandards.Step(now.State, met, HomeSurroundings.Neglected(em, e), roll);
                if (next.Level > now.Level) result.Risen++;
                else if (next.Level < now.Level) result.Fallen++;
                em.SetComponentData(e, new HomeStandard { State = next });
            }

            if (result.New + result.Risen + result.Fallen > 0) Revision++;
            return result;
        }

        /// <summary>A loaded game's levels are in: whoever keeps them reads them again.</summary>
        internal static void Loaded() => Revision++;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Enabled = true;
        }
    }

    /// <summary>
    /// Saves how well each building's homes are looked after (issue #660), by
    /// its persistent id: level, months earning the next, months lacking its
    /// own. The buildings are <c>zoning.buildings</c>'s. A game saved before it
    /// has none: every building is looked at on its first day.
    /// </summary>
    [SaveSection]
    public sealed class HomeStandardSaveSection : SaveSection
    {
        public override string Id => "zoning.home-standards";
        public override int Version => 1;

        /// <summary>After the buildings (410) it is about, before the households (450) who pay for them.</summary>
        public override int Order => 419;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> homes = w.Owned(ComponentType.ReadOnly<HomeStandard>(), ComponentType.ReadOnly<Building>());
            w.Out.Write(homes.Count);
            foreach (Entity e in homes)
            {
                HomeStandardState s = em.GetComponentData<HomeStandard>(e).State;
                w.WriteEntity(e);
                w.Out.Write((byte)s.Level);
                w.Out.Write(s.MonthsEarned);
                w.Out.Write(s.MonthsMissing);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var state = new HomeStandardState
                {
                    Level = (HomeLevel)math.min((int)r.In.ReadByte(), HomeStandards.Top),
                    MonthsEarned = r.In.ReadByte(),
                    MonthsMissing = r.In.ReadByte(),
                };
                if (e == Entity.Null || !em.Exists(e)) continue;
                var standard = new HomeStandard { State = state };
                if (em.HasComponent<HomeStandard>(e)) em.SetComponentData(e, standard);
                else em.AddComponentData(e, standard);
            }

            HomeStandardSystem.Loaded();
        }
    }
}
