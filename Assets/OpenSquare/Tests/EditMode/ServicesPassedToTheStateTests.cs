using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A save from before #1583, when the town ran the universities whatever its ruleset said: one it had closed or cut
    /// back runs in full again where the ruleset gives universities to the state, as the town can no longer change it.
    /// </summary>
    public class ServicesPassedToTheStateTests
    {
        World m_World;
        ServiceRegistry m_Registry;
        ServiceOwnership m_Ownership;
        GameSetup m_Setup;
        bool m_Editor;

        [SetUp]
        public void SetUp()
        {
            m_Registry = ServiceRegistry.Current;
            m_Ownership = ServiceOwnership.Current;
            m_Setup = GameSetup.Current;
            m_Editor = GameSession.IsScenarioEditor;
            GameSession.IsScenarioEditor = false;
            GameSetup.Current = new GameSetup();
            var r = new ServiceRegistry();
            foreach (string category in new[] { "education.primary", "education.higher", "health" })
            {
                r.Register(new ServiceCategory(category, category));
                r.Register(new ServiceType { Id = category + ".a", Name = category, CategoryId = category, Capacity = 100, Staff = 10 });
            }

            ServiceRegistry.Current = r;
            var o = new ServiceOwnership();
            o.Set("education.primary", ServiceOwner.Shared);
            o.Set("education.higher", ServiceOwner.State);
            o.Set("health", ServiceOwner.State);
            ServiceOwnership.Current = o;
            m_World = NewWorld();
            foreach (ServiceType type in r.Types)
            {
                int id = ServiceBuildings.Place(m_World.EntityManager, type, 0u, new float2(type.Key % 100, 0f), 0f, 0);
                ServiceBuildings.SetOpen(m_World.EntityManager, id, false);
                ServiceLevelStore.Set(m_World.EntityManager, type.CategoryId, 5_000);
            }
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            ServiceRegistry.Current = m_Registry;
            ServiceOwnership.Current = m_Ownership;
            GameSetup.Current = m_Setup;
            GameSession.IsScenarioEditor = m_Editor;
        }

        static World NewWorld()
        {
            var world = new World("Services passed to the state");
            Entity clock = world.EntityManager.CreateEntity(typeof(SimClock));
            world.EntityManager.SetComponentData(clock, SimClock.Create(1, GameCalendar.DefaultStartMs));
            return world;
        }

        /// <summary>The categories with an open building, and those at full service, after a load of the town as saved by a version.</summary>
        (string[] open, string[] full) Load(int buildingsVersion, int levelsVersion)
        {
            var sections = new SaveSection[] { new ServiceBuildingSaveSection(), new ServiceLevelSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(m_World.EntityManager, sections, warnings);
            SaveChunk buildings = chunks.Single(c => c.Id == "services.buildings");
            buildings.Version = buildingsVersion;
            if (buildingsVersion < 4)
            {
                // Who is served by what comes last, and was written by category before #1864: here no categories, homes or loads.
                using var coverage = new MemoryStream();
                using (var w = new BinaryWriter(coverage)) ServiceBuildings.Coverage(m_World.EntityManager).Write(w);
                buildings.Data = buildings.Data.Take(buildings.Data.Length - coverage.ToArray().Length).Concat(new byte[3 * sizeof(int)]).ToArray();
            }

            chunks.Single(c => c.Id == "services.levels").Version = levelsVersion;
            using World loaded = NewWorld();
            WorldSaver.Restore(loaded.EntityManager, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
            string[] open = ServiceBuildings.All(loaded.EntityManager).Where(b => b.Open).Select(b => ServiceRegistry.Current.Find(b.TypeKey).CategoryId).ToArray();
            ServiceLevels levels = ServiceLevelStore.Of(loaded.EntityManager);
            return (open, ServiceRegistry.Current.Categories.Select(c => c.Id).Where(id => levels.LevelBp(id) == ServiceLevels.FullBp).ToArray());
        }

        [Test]
        public void AnOlderSavesUniversityRunsInFullAgain()
        {
            (string[] open, string[] full) = Load(2, 1);
            Assert.That(open, Is.EqualTo(new[] { "education.higher" }), "the town still runs its schools, and always knew the state ran health");
            Assert.That(full, Is.EqualTo(new[] { "education.higher" }));
        }

        [Test]
        public void ASaveOfTodayStaysAsItIs()
        {
            foreach (int version in new[] { 3, 4 })
            {
                (string[] open, string[] full) = Load(version, 2);
                Assert.That(open, Is.Empty);
                Assert.That(full, Is.Empty);
            }
        }

        [Test]
        public void InGodModeThePlayersChoiceStays()
        {
            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            (string[] open, string[] full) = Load(2, 1);
            Assert.That(open, Is.Empty);
            Assert.That(full, Is.Empty);
        }
    }
}
