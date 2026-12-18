using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The simulation detail in a city (#816): set by its command, kept in
    /// the clock's save section, older saves at Full, unknown values refused.
    /// Unity only (an Entities world).
    /// </summary>
    public class SimulationDetailWorldTests
    {
        static readonly SaveSection[] Sections = { new ClockSaveSection() };
        World m_World;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Simulation detail");
            ClockSaveSection.Set(Em, SimClock.Create(7, GameCalendar.DefaultStartMs, CalendarPace.WeekPerHour));
        }

        [TearDown]
        public void TearDown()
        {
            if (m_World != null && m_World.IsCreated) m_World.Dispose();
        }

        SimClock Clock()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            return q.GetSingleton<SimClock>();
        }

        [Test]
        public void TheCommandSetsItAndTheDaySamplesByIt()
        {
            Assert.That(Clock().Detail, Is.EqualTo(SimulationDetail.Full));
            Assert.That(Clock().TripSampleEvery, Is.EqualTo(7));
            new SetSimulationDetailCommand(SimulationDetail.Light).Apply(Em, 0);
            Assert.That(Clock().Detail, Is.EqualTo(SimulationDetail.Light));
            Assert.That(Clock().TripSampleEvery, Is.EqualTo(28));

            var hostile = new SetSimulationDetailCommand((SimulationDetail)200);
            Assert.That(hostile.Validate(), Is.Not.Null);
            hostile.Apply(Em, 1);
            Assert.That(Clock().Detail, Is.EqualTo(SimulationDetail.Light), "an unknown detail changes nothing");
            Assert.That(new SetSimulationDetailCommand(SimulationDetail.Reduced).Validate(), Is.Null);
        }

        [Test]
        public void ItIsSavedWithTheClock()
        {
            new SetSimulationDetailCommand(SimulationDetail.Reduced).Apply(Em, 0);
            List<SaveChunk> saved = WorldSaver.Capture(Em, Sections, new List<string>());
            ClockSaveSection.Set(Em, SimClock.Create(7, GameCalendar.DefaultStartMs));
            WorldSaver.Restore(Em, saved, Sections, new List<string>());
            Assert.That(Clock().Detail, Is.EqualTo(SimulationDetail.Reduced));
            Assert.That(Clock().Pace, Is.EqualTo(CalendarPace.WeekPerHour));
        }

        [Test]
        public void AnOlderSaveIsAtFullDetailAndAnUnknownOneIsRefused()
        {
            new SetSimulationDetailCommand(SimulationDetail.Light).Apply(Em, 0);
            List<SaveChunk> saved = WorldSaver.Capture(Em, Sections, new List<string>());
            SaveChunk chunk = saved.Find(c => c.Id == "core.clock");
            Assert.That(chunk.Version, Is.EqualTo(2));

            // Version 1: the same bytes without the detail's.
            byte[] v1 = new byte[chunk.Data.Length - 1];
            System.Array.Copy(chunk.Data, v1, v1.Length);
            WorldSaver.Restore(Em, new List<SaveChunk> { new SaveChunk("core.clock", 1, v1) }, Sections, new List<string>());
            Assert.That(Clock().Detail, Is.EqualTo(SimulationDetail.Full));
            Assert.That(Clock().Pace, Is.EqualTo(CalendarPace.WeekPerHour));

            byte[] bad = (byte[])chunk.Data.Clone();
            bad[bad.Length - 1] = 77;
            Assert.That(() => WorldSaver.Restore(Em, new List<SaveChunk> { new SaveChunk("core.clock", 2, bad) }, Sections, new List<string>()),
                Throws.InstanceOf<InvalidDataException>().Or.InnerException.InstanceOf<InvalidDataException>());
        }
    }
}
