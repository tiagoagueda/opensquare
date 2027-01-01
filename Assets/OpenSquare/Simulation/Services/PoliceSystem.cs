using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Services
{
    /// <summary>
    /// Runs the police (issue #285, docs/design/SERVICES.md "Police") once per
    /// movement-clock tick, after the service vehicles
    /// (<see cref="ServiceDispatchSystem"/>):
    /// <list type="bullet">
    /// <item>each new game hour, draws the hour's incidents from the crime
    /// layer (#287) and calls patrol cars to them as emergencies, to one in
    /// <see cref="SimClock.TripSampleEvery"/> at the faster paces, for all of them (#1862);
    /// in a city without patrol cars each goes unanswered, or to the state's own police where it runs them (#1867);</item>
    /// <item>every <see cref="PoliceRules.PatrolRoundSeconds"/>, sends spare
    /// cars to patrol the worst streets near their stations;</item>
    /// <item>files the arrests made since the last update with the courts
    /// (<see cref="JusticeStore.FileArrests"/>, #286);</item>
    /// <item>each new game day, applies the harm of the serious crimes since the last to
    /// households, shops and people near them (<see cref="ApplyHarms"/>, #1867), and lets the police presence fade.</item>
    /// </list>
    /// Saved by <see cref="PoliceSaveSection"/>.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(ServiceDispatchSystem))]
    public sealed partial class PoliceSystem : SystemBase
    {
        ServiceDispatcher m_Dispatcher;
        int m_PendingArrests;

        /// <summary>The world's police: incidents, totals, arrests (subscribe to <see cref="PoliceDepartment.Arrested"/>).</summary>
        public PoliceDepartment Department { get; } = new PoliceDepartment();

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            Department.Arrested += a => m_PendingArrests += a.Weight;
            m_Dispatcher = World.GetOrCreateSystemManaged<ServiceDispatchSystem>().Dispatcher;
            Department.Attach(m_Dispatcher);
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            ServiceDispatcher dispatcher = Dispatcher();
            Department.Seed = clock.WorldSeed;
            FileArrests();
            if (clock.StartedNewDay && Department.HarmCount > 0)
            {
                CompleteDependency();
                ApplyHarms(EntityManager, Department, EconomySession.Current, HealthSystem.CareOf(World), clock);
            }

            if (dispatcher == null) return;

            NumberLayerSet layers = BindLayers();
            long hour = GameCalendar.FloorDiv(clock.CalendarMs, GameCalendar.MsPerHour);
            ulong roundTicks = (ulong)PoliceRules.PatrolRoundSeconds * SimConstants.TicksPerSecond;
            bool newHour = hour != Department.LastHour;
            bool patrolRound = clock.Tick % roundTicks == 0;
            if (newHour || patrolRound)
            {
                List<ServicePoint> points = ServiceBuildings.Points(EntityManager);
                bool police = HasPolice(points);
                if (police && layers != null && Department.Presence == null)
                {
                    Department.Presence = layers.GetOrCreateMetres(PoliceRules.PresenceLayer, NumberLayerKind.Saved, PoliceRules.PresenceCellMetres, 0f, 0f, 100f, 0.5f);
                }

                NumberLayer crime = layers?.Get(PoliceRules.CrimeLayer);
                if (newHour) Department.RollIncidents(dispatcher, crime, hour, clock.Tick, ServiceRounds.WeightOf(clock.TripSampleEvery), police);
                if (police && patrolRound) Department.PlanPatrols(dispatcher, points, crime, (long)(clock.Tick / roundTicks), clock.Tick);
            }

            // As often by the movement clock at every pace: patrols go by it too.
            if (clock.StartedNewDay && clock.DayNumber % TripSampling.SampleEvery(clock.Pace) == 0) Department.FadePresence();
        }

        /// <summary>
        /// Who runs the police, and the map's layers they mark: presence (made with the first police), arrests and missed calls (#1867).
        /// Also right after a load, so the first tick marks them as it does in the game that went on.
        /// </summary>
        NumberLayerSet BindLayers()
        {
            NumberLayerSet layers = MapSession.HasMap ? MapSession.Current.NumberLayers : null;
            Department.Presence = layers?.Get(PoliceRules.PresenceLayer);
            Department.StateOnDuty = ServiceOwnership.OwnerIn(PoliceRules.Category) == ServiceOwner.State;
            Department.ArrestsMade = layers == null ? null : Crime.ResponseLayer(layers, Crime.ArrestsLayer);
            Department.MissedCalls = layers == null ? null : Crime.ResponseLayer(layers, Crime.MissedLayer);
            return layers;
        }

        /// <summary>
        /// The victims of the serious and violent crimes since the last day (#1867), each crime once: a burglary or robbery takes
        /// money from a household near it, or from a shop's takings; an assault hurts somebody, an emergency of the
        /// health service like any other accident. Nobody loses more than they have. Households in id order, firms in theirs,
        /// picked by the crime's own draw. The money leaves the city, as what is stolen does. Public so tests can run it.
        /// </summary>
        public static void ApplyHarms(EntityManager em, PoliceDepartment police, EconomyWorld economy, HealthCare care, in SimClock clock)
        {
            List<CrimeHarm> harms = police.TakeHarms();
            if (harms.Count == 0) return;
            using NativeArray<Entity> households = HouseholdOps.SortedHouseholds(em, Allocator.Temp);
            var homes = new VictimMap();
            for (int i = 0; i < households.Length; i++)
            {
                Household h = em.GetComponentData<Household>(households[i]);
                if (!h.IsHomeless) homes.Add(i, h.HomePosition.x, h.HomePosition.z);
            }

            var shops = new VictimMap();
            if (economy != null)
            {
                foreach (Firm f in economy.Firms)
                {
                    if (f.State == FirmState.Active && f.HasPremises && f.Industry != null && f.Industry.CustomerFacing) shops.Add(f.Id, f.Position.X, f.Position.Z);
                }
            }

            int sampleEvery = ServiceRounds.WeightOf(clock.TripSampleEvery);
            foreach (CrimeHarm harm in harms)
            {
                if (harm.AtFirm)
                {
                    int firm = shops.Pick(harm.Place.X, harm.Place.Z, harm.Draw);
                    if (firm >= 0)
                    {
                        Robbed(police, economy.RobFirm(firm, harm.Loss(PoliceRules.FirmLossCents)));
                        continue;
                    }
                }

                if (harm.Violent && !harm.Hurts) continue;
                int home = homes.Pick(harm.Place.X, harm.Place.Z, harm.Draw);
                if (home < 0) continue;
                Household victim = em.GetComponentData<Household>(households[home]);
                if (harm.Violent)
                {
                    DynamicBuffer<Person> members = em.GetBuffer<Person>(households[home], true);
                    if (care == null || members.Length == 0) continue;
                    ulong draw = PoliceRules.Hash(harm.Draw, 0xA55A17UL);
                    Person p = members[(int)(draw % (ulong)members.Length)];
                    int age = Demography.AgeOn(p.BirthDay, (int)clock.DayNumber);
                    bool critical = (int)((draw >> 8) % 100UL) < HealthRules.CriticalPercent(EmergencyCause.Accident, age);
                    // At the faster paces one ambulance in so many drives, as for every emergency (#289).
                    bool dispatch = (draw >> 16) % (ulong)sampleEvery == 0;
                    care.Report(victim.Id, p.Id, age, EmergencyCause.Accident, critical, harm.Place.X, harm.Place.Z, clock.CalendarMs, (uint)(draw >> 32), dispatch);
                    police.Stats.Hurt++;
                    continue;
                }

                long taken = System.Math.Max(0L, System.Math.Min(harm.Loss(PoliceRules.HouseholdLossCents), victim.CashCents));
                victim.CashCents -= taken;
                em.SetComponentData(households[home], victim);
                Robbed(police, taken);
            }
        }

        static void Robbed(PoliceDepartment police, long cents)
        {
            if (cents <= 0) return;
            police.Stats.Robbed++;
            police.Stats.LossCents += cents;
        }

        /// <summary>
        /// Whether the city has any police building with cars (open or not):
        /// without one there is nobody to call, and every incident goes unanswered (#1867).
        /// </summary>
        static bool HasPolice(List<ServicePoint> points)
        {
            ServiceRegistry registry = ServiceRegistry.Current;
            foreach (ServicePoint p in points)
            {
                ServiceType t = registry.Find(p.TypeKey);
                if (t?.Vehicles != null && t.Vehicles.Count > 0 && t.CategoryId == PoliceRules.Category) return true;
            }

            return false;
        }

        ServiceDispatcher Dispatcher()
        {
            ServiceDispatcher d = ServiceDispatchSystem.Of(World);
            if (d != m_Dispatcher && d != null) Department.Attach(d);
            m_Dispatcher = d;
            return d;
        }

        void FileArrests()
        {
            if (m_PendingArrests <= 0) return;
            JusticeStore.FileArrests(EntityManager, m_PendingArrests);
            m_PendingArrests = 0;
        }

        /// <summary>The police of a world, or null when it has no such system.</summary>
        public static PoliceDepartment Of(World world) => world == null || !world.IsCreated ? null : world.GetExistingSystemManaged<PoliceSystem>()?.Department;

        /// <summary>Arrests not yet filed with the courts (saved, so a game saved mid-tick loses none).</summary>
        internal int PendingArrests
        {
            get => m_PendingArrests;
            set => m_PendingArrests = value;
        }

        /// <summary>Hands the handlers to the dispatcher again (after a load replaced its state; handlers are kept, but a new dispatcher needs them).</summary>
        internal void Reattach()
        {
            m_Dispatcher = null;
            Dispatcher();
            BindLayers();
            // The vehicles move before this system's first update after the load, and arrests are drawn then too.
            using EntityQuery clock = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (clock.TryGetSingleton(out SimClock now)) Department.Seed = now.WorldSeed;
        }
    }

    /// <summary>
    /// The police in saved games (<see cref="PoliceDepartment.Write"/>): the
    /// totals, the last hour drawn, the incidents not yet over and the harm not yet applied, with the
    /// arrests not yet filed. Read after the service vehicles
    /// (<see cref="ServiceDispatchSaveSection"/>, 545), whose jobs answer the
    /// incidents; incidents whose job is gone are counted unanswered. The
    /// presence layer is a saved number layer (<c>core.number-layers</c>).
    /// So are arrests and missed calls (#1867). A save without it had no police.
    /// </summary>
    [SaveSection]
    public sealed class PoliceSaveSection : SaveSection
    {
        public override string Id => "services.police";
        public override int Version => PoliceDepartment.SaveVersion;

        /// <summary>Right after the service vehicles (545).</summary>
        public override int Order => 546;

        public override void Write(SaveWriter w)
        {
            PoliceSystem system = w.EntityManager.World.GetExistingSystemManaged<PoliceSystem>();
            w.Out.Write(system != null);
            if (system == null) return;
            w.Out.Write(system.PendingArrests);
            system.Department.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            PoliceSystem system = r.EntityManager.World.GetExistingSystemManaged<PoliceSystem>();
            if (!r.In.ReadBoolean())
            {
                Reset(r, system);
                return;
            }

            int pending = r.In.ReadInt32();
            if (system == null)
            {
                new PoliceDepartment().Read(r.In, r.Version); // skip it
                return;
            }

            system.PendingArrests = pending;
            system.Department.Read(r.In, r.Version);
            Reconcile(r, system);
        }

        public override void ReadMissing(SaveReader r) => Reset(r, r.EntityManager.World.GetExistingSystemManaged<PoliceSystem>());

        static void Reset(SaveReader r, PoliceSystem system)
        {
            if (system == null) return;
            system.PendingArrests = 0;
            system.Department.Clear();
            Reconcile(r, system);
        }

        static void Reconcile(SaveReader r, PoliceSystem system)
        {
            system.Reattach();
            ServiceDispatcher dispatcher = ServiceDispatchSystem.Of(r.EntityManager.World);
            if (dispatcher != null) system.Department.Reconcile(dispatcher);
        }
    }
}
