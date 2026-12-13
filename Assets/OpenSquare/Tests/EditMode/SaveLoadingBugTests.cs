using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using UnityEngine.TestTools;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Saves and loading (#1071, #1038): the rule state's lists and a vehicle
    /// profile's cars are bounded, a map reference that cannot be checked is
    /// refused with its reason, and a refused start leaves the running
    /// scenario. Unity only (they touch ECS worlds and the game's content).
    /// </summary>
    public class SaveLoadingBugTests
    {
        World m_World;

        [TearDown]
        public void TearDown()
        {
            if (m_World != null && m_World.IsCreated) m_World.Dispose();
            m_World = null;
            Scenarios.Clear();
            GameSetup.Current = new GameSetup();
            CommandQueue.Clear();
        }

        static byte[] Bytes(Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                write(w);
            }

            return stream.ToArray();
        }

        [Test]
        public void ARuleStateListLongerThanItsCapIsRefusedBeforeAnyElementIsAdded()
        {
            m_World = new World("Rules lists");
            ClockSaveSection.Set(m_World.EntityManager, SimClock.Create(1, GameCalendar.DefaultStartMs));
            var section = new RulesSaveSection();
            // A count within the general cap but far above the section's, then a megabyte of bytes that would each read as an empty text.
            byte[] payload = Bytes(w =>
            {
                w.Write(true);
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write(false);
                w.Write(1 << 22);
                w.Write(new byte[1 << 20]);
            });
            var chunks = new List<SaveChunk>
            {
                new SaveChunk(WorldSaver.EntitiesChunk, 1, BitConverter.GetBytes(PersistentIds.First).Concat(BitConverter.GetBytes(0)).ToArray()),
                new SaveChunk(section.Id, section.Version, payload),
            };
            Assert.Throws<InvalidDataException>(() => WorldSaver.Restore(m_World.EntityManager, chunks, new SaveSection[] { section }, new List<string>()));
        }

        [Test]
        public void AVehicleProfileWithAnAbsurdCarCountIsRefused()
        {
            byte[] hostile = Bytes(w =>
            {
                for (int i = 0; i < 6; i++) w.Write(1f);
                w.Write(true);
                w.Write("some.train");
                w.Write(false);
                w.Write(2_000_000_000);
                w.Write(0);
                w.Write(false);
                w.Write((ushort)0);
            });
            Assert.Throws<InvalidDataException>(() => TrafficSim.ReadProfile(new BoundedBinaryReader(new MemoryStream(hostile)), 13));

            byte[] fine = Bytes(w =>
            {
                for (int i = 0; i < 6; i++) w.Write(1f);
                w.Write(false);
                w.Write(false);
                w.Write(12);
                w.Write(2);
                w.Write(false);
                w.Write((ushort)0);
            });
            AgentProfile read = TrafficSim.ReadProfile(new BoundedBinaryReader(new MemoryStream(fine)), 13);
            Assert.That(read.Cars, Is.EqualTo(12));
        }

        [Test]
        public void ADamagedMapReferenceIsRefusedWithAReasonInsteadOfThrowing()
        {
            var file = new SaveFile();
            file.Chunks.Add(new SaveChunk("core.map", 1, new byte[] { 1 })); // says there is a map, then ends
            var errors = new List<string>();
            MapSaveSection.Reference found = null;
            Assert.DoesNotThrow(() => found = MapSaveSection.Resolve(file, errors));
            Assert.That(found, Is.Null);
            Assert.That(errors, Is.Not.Empty);
        }

        [Test]
        public void ARefusedStartLeavesTheRunningScenarioInForce()
        {
            SimClock clock = SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 3, 1, 6));
            Scenario running = Scenario.FromSource("test.keeps", "return { id = 'keeps', name = 'Keeps' }", "keeps.lua", clock);
            Scenarios.Activate(running);
            var errors = new List<string>();
            LogAssert.ignoreFailingMessages = true;
            try
            {
                Assert.That(GameContent.StartGame(new[] { new ModRequest("no.such.package") }, null, null, errors), Is.False);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }

            Assert.That(errors, Is.Not.Empty);
            Assert.That(Scenarios.Current, Is.SameAs(running), "a start that did not resolve keeps what runs");
        }
    }
}
