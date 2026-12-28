using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A flood over a substation and farm fields in a running world (issue #1815): off, damaged, back after it; crops lost; saved.</summary>
    public class FloodSparesSystemTests
    {
        sealed class Flat : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int i = 0; i < heights.Length; i++) heights[i] = 10f;
            }

            public void Dispose()
            {
            }
        }

        /// <summary>Flood water of one depth west of x = 200.</summary>
        sealed class Water : IFloodDepthSource
        {
            float m_Depth;
            public uint Revision { get; private set; }

            public float Depth
            {
                set
                {
                    m_Depth = value;
                    Revision++;
                }
            }

            public void AddDepths(NumberLayer layer) => FloodDepth.Raise(layer, 0f, 0f, 400f, m_Depth);
        }

        static readonly float3 WetSite = new float3(0f, 10f, 0f), DrySite = new float3(500f, 10f, 0f);
        static readonly WeatherSample Warm = new WeatherSample(250, 0, 0);
        World m_World;
        UtilitySystem m_System;
        Water m_Water;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Flood Spares Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 6, 14, 12)));
            m_System = m_World.CreateSystemManaged<UtilitySystem>();
            m_System.TestWeather = Warm;
            UtilityRules.Current = null;
            UtilityStatus.Clear();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Flat()), "Flat");
            FloodDamageSession.Reset();
            DisasterDamage.Reset();
            FarmingSession.Reset();
            NotificationFeed.Clear();
            m_Water = new Water();
            FloodDepthSession.Register(m_Water);
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            FloodDepthSession.Unregister(m_Water);
            FloodDepthSession.Reset();
            FarmingSession.Reset();
            MapSession.Close();
            FloodDamageSession.Reset();
            DisasterDamage.Reset();
            UtilityStatus.Clear();
            NotificationFeed.Clear();
        }

        void Hours(int hours)
        {
            for (int i = 0; i < hours; i++)
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                SimClock clock = q.GetSingleton<SimClock>();
                clock.CalendarMs += GameCalendar.MsPerHour;
                q.SetSingleton(clock);
                m_System.SolveNow();
            }
        }

        Entity Substation(float3 at)
        {
            new PlaceUtilityFacilityCommand("power.substation", at, 0f, editor: true).Apply(Em, 0);
            return Find(Em, at);
        }

        static Entity Find(EntityManager em, float3 at)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(UtilityFacility));
            using var entities = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (math.distance(em.GetComponentData<UtilityFacility>(e).Position.xz, at.xz) < 5f) return e;
            }

            return Entity.Null;
        }

        [Test]
        public void AFloodedSubstationStopsIsDamagedAndRunsAgain()
        {
            Entity wet = Substation(WetSite), dry = Substation(DrySite);
            Assume.That(wet, Is.Not.EqualTo(Entity.Null));
            Assume.That(dry, Is.Not.EqualTo(Entity.Null));
            m_Water.Depth = 0.6f;
            Hours(1);
            Assert.That(FloodDamageSession.IsStopped(wet), Is.False, "60 cm does not stop it");

            m_Water.Depth = 2f;
            Hours(2);
            Assert.That(FloodDamageSession.IsStopped(wet), Is.True);
            Assert.That(UtilityStatus.Facilities.ContainsKey(wet), Is.False, "the network runs without it");
            Assert.That(FloodDamageSession.IsStopped(dry), Is.False);
            DamageRecord damage = DisasterDamage.RecordOf(Em, wet);
            Assert.That(damage, Is.Not.Null, "it is damaged through the shared model");
            Assert.That(damage.Cause, Is.EqualTo(DisasterHazard.Water));
            Assert.That(damage.SeverityPermille, Is.EqualTo(FacilityFlood.DamagePermille(FloodSite.Substation, 2000)));
            Assert.That(FloodDamageSession.Event.Facilities, Is.EqualTo(1));
            long cost = FloodDamageSession.Event.CityCents;
            Assert.That(cost, Is.GreaterThan(0));

            m_Water.Depth = 0f;
            Hours(24);
            Assert.That(FloodDamageSession.Event.CityCents, Is.EqualTo(cost), "charged once");
            Assert.That(FloodDamageSession.IsStopped(wet), Is.True, "drying out");
            Assert.That(FloodDamageSession.Active, Is.False, "the flood is over");
            Hours(24 * 14);
            Assert.That(FloodDamageSession.IsStopped(wet), Is.False);
            Hours(1);
            Assert.That(UtilityStatus.Facilities.ContainsKey(wet), Is.True, "back on the network");
        }

        [Test]
        public void OpenWaterworksStopWhereASubstationRunsOn()
        {
            Entity substation = Substation(WetSite);
            var worksAt = new float3(-200f, 10f, 200f);
            new PlaceUtilityFacilityCommand("water.treatment_works", worksAt, 0f, editor: true).Apply(Em, 0);
            Entity works = Find(Em, worksAt);
            Assume.That(works, Is.Not.EqualTo(Entity.Null));
            m_Water.Depth = 0.61f;
            Hours(2);
            Assert.That(FloodDamageSession.IsStopped(substation), Is.False);
            Assert.That(FloodDamageSession.IsStopped(works), Is.True);
            Assert.That(DisasterDamage.RecordOf(Em, works).SeverityPermille, Is.InRange(75, 85), "8 % at 2 ft");
        }

        [Test]
        public void RaisedGroundKeepsASiteDry()
        {
            Entity site = Substation(WetSite);
            UtilityFacility f = Em.GetComponentData<UtilityFacility>(site);
            f.Position.y += 1.5f;
            Em.SetComponentData(site, f);
            m_Water.Depth = 2f;
            Hours(2);
            Assert.That(FloodDamageSession.IsStopped(site), Is.False);
        }

        [Test]
        public void CropsUnderWaterAreLostAndOthersAreNot()
        {
            FarmFields fields = Sown(0f, 500f);
            m_Water.Depth = 1f;
            Hours(24);
            Assert.That(fields.TryGetAt(0f, 0f, out FarmField drowned), Is.True);
            Assert.That(fields.TryGetAt(500f, 0f, out FarmField dry), Is.True);
            Assert.That(drowned.ConditionPermille, Is.LessThan(dry.ConditionPermille));
            Assert.That(FloodDamageSession.Event.Fields, Is.EqualTo(1), "one field, counted once");
            m_Water.Depth = 0f;
            Hours(2);
            int left = Condition(fields);
            Hours(5);
            Assert.That(Condition(fields), Is.EqualTo(left), "nothing more is lost once the water has gone");
        }

        /// <summary>A game loaded from what this one saved: its world and utility system, not ticked yet.</summary>
        World Load(out UtilitySystem system)
        {
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, SaveRegistry.Sections, warnings);
            var loaded = new World("Loaded Flood Spares World");
            using (EntityQuery q = Em.CreateEntityQuery(typeof(SimClock)))
            {
                Entity clock = loaded.EntityManager.CreateEntity(typeof(SimClock));
                loaded.EntityManager.SetComponentData(clock, q.GetSingleton<SimClock>());
            }

            system = loaded.CreateSystemManaged<UtilitySystem>();
            system.TestWeather = Warm;
            WorldSaver.Restore(loaded.EntityManager, chunks, SaveRegistry.Sections, warnings);
            Assert.That(warnings, Is.Empty);
            return loaded;
        }

        /// <summary>Lets some minutes pass in this game as in play: solved on its schedule.</summary>
        void Minutes(int minutes)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            SimClock clock = q.GetSingleton<SimClock>();
            clock.CalendarMs += minutes * GameCalendar.MsPerHour / 60;
            q.SetSingleton(clock);
            m_System.Update();
        }

        static int Notices(string title)
        {
            int n = 0;
            foreach (Notification notice in NotificationFeed.Filter(Importance.Info))
            {
                if (notice.Title == title) n++;
            }

            return n;
        }

        [Test]
        public void AFloodOverFieldsAloneGoesOnWhileNoTimePassesAndAfterALoad()
        {
            Sown(0f);
            Minutes(10);
            m_Water.Depth = 1f;
            for (int k = 0; k < 36; k++) Minutes(10);
            Assume.That(FloodDamageSession.Active, Is.True);
            Assume.That(FloodDamageSession.Event.Fields, Is.EqualTo(1));

            m_System.SolveNow();   // as after a change made while the game is paused
            Assert.That(FloodDamageSession.Active, Is.True, "the water still stands");

            using World loaded = Load(out UtilitySystem system);
            system.Update();
            Assert.That(FloodDamageSession.Active, Is.True, "after a load too");
            Assert.That(FloodDamageSession.Fields.Count, Is.EqualTo(1));
            Assert.That(FloodDamageSession.Event.Fields, Is.EqualTo(1), "counted once");
            Assert.That(Notices("The flood has gone down"), Is.Zero);
        }

        [Test]
        public void ALoadRepeatsTheLastSolveWithTheSitesItHad()
        {
            Entity site = Substation(WetSite);
            Minutes(10);
            m_Water.Depth = 2f;
            Minutes(10);   // this solve still ran with it, then the water stopped it
            Assume.That(FloodDamageSession.IsStopped(site), Is.True);
            Assume.That(UtilityStatus.Facilities.ContainsKey(site), Is.True);
            using (World loaded = Load(out UtilitySystem system))
            {
                system.Update();
                Entity there = Find(loaded.EntityManager, WetSite);
                Assert.That(FloodDamageSession.IsStopped(there), Is.True);
                Assert.That(UtilityStatus.Facilities.ContainsKey(there), Is.True, "as in the game that was saved, until the next solve");
            }
        }

        static int Condition(FarmFields fields) => fields.TryGetAt(0f, 0f, out FarmField f) ? f.ConditionPermille : -1;

        /// <summary>A field at each x, grown until both hold a crop.</summary>
        static FarmFields Sown(params float[] xs)
        {
            var climate = ClimateCatalog.Lisbon;
            var plans = new List<FieldPlan>();
            for (int k = 0; k < xs.Length; k++)
            {
                plans.Add(new FieldPlan { Id = (ulong)(4 * k + 4), FarmId = (ulong)(k + 1), X = xs[k], ForwardZ = 1f, HalfWidth = 25f, HalfDepth = 40f, Role = FarmRole.Arable });
            }

            FarmFields fields = FarmingSession.Current;
            fields.Sync(plans, climate, _ => SoilFertility.Prime, 0);
            for (long day = 0; day < 730; day++)
            {
                int doy = (int)(day % 365);
                float mean = Climate.Daily(climate.MeanTemperature, doy);
                fields.StepDay(new FarmDay { DayNumber = day, DayOfYear = doy, MeanTemperature = mean, MinTemperature = mean - 3f, FieldWorkPermille = 1000 }, climate, _ => SoilFertility.Prime);
                bool all = true;
                foreach (FarmField f in fields.Fields) all &= f.Stage != FieldStage.Bare;
                if (all) return fields;
            }

            Assert.Inconclusive("no crop was sown");
            return fields;
        }

        [Test]
        public void AStoppedSiteIsStillStoppedAfterALoad()
        {
            Entity wet = Substation(WetSite);
            m_Water.Depth = 2f;
            Hours(2);
            Assume.That(FloodDamageSession.Facilities.TryGetValue(wet, out FloodDamageRecord before), Is.True);
            FloodDamageSession.Fields.Add(12);
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, SaveRegistry.Sections, warnings);
            FloodDamageSession.Reset();

            using var loaded = new World("Loaded Flood Spares World");
            Entity clock = loaded.EntityManager.CreateEntity(typeof(SimClock));
            loaded.EntityManager.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 6, 14, 14)));
            WorldSaver.Restore(loaded.EntityManager, chunks, SaveRegistry.Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(FloodDamageSession.Facilities.TryGetValue(Find(loaded.EntityManager, WetSite), out FloodDamageRecord after), Is.True);
            Assert.That(after.RepairUntilMs, Is.EqualTo(before.RepairUntilMs));
            Assert.That(after.DamagePermille, Is.EqualTo(before.DamagePermille));
            Assert.That(FloodDamageSession.Fields, Is.EquivalentTo(new ulong[] { 12 }));
            Assert.That(FloodDamageSession.Total.Facilities, Is.EqualTo(1));
        }
    }
}
