using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Storm water let into the game's rivers and drained off their land between two steps (issue #1814), and its save.</summary>
    public class RiverFlowSessionTests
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

        static readonly long Start = GameCalendar.ToMilliseconds(2027, 11, 14, 12);
        World m_World;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("River Flow Session Test World");
            Open();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            RiverFlowSession.Reset();
            MapSession.Close();
        }

        /// <summary>A flat map 2 km across with a stream 6 m wide from its middle to the east edge; its rivers have not started.</summary>
        static void Open()
        {
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Flat())
            {
                WaterLines = new[] { new WaterLine { Kind = "stream", Width = 6f, Points = new[] { new float2(-200f, 0f), new float2(1000f, 0f) } } },
            };
            MapSession.Open(map, "Stream");
            RiverFlowSession.Reset();
        }

        /// <summary>The river's flow after some hours of rain, with this let in or drained each hour.</summary>
        double After(int hours, double rainMmPerHour, long putMlPerS = 0, long drainedMlPerS = 0)
        {
            Open();
            Hours(0, hours, rainMmPerHour, putMlPerS, drainedMlPerS);
            return RiverFlowSession.Current.Reach(0).FlowM3s;
        }

        void Hours(int from, int hours, double rainMmPerHour, long putMlPerS = 0, long drainedMlPerS = 0)
        {
            for (int h = from; h < from + hours; h++)
            {
                RiverFlowSession.AddPut(0, putMlPerS, GameCalendar.MsPerHour);
                RiverFlowSession.AddDrained(0, drainedMlPerS, GameCalendar.MsPerHour);
                RiverFlowSession.AddWeather(m_World.EntityManager, Start + h * GameCalendar.MsPerHour, GameCalendar.MsPerHour, rainMmPerHour, 10d);
            }
        }

        [Test]
        public void WhatOutfallsLetInRaisesTheRiverByAsMuch()
        {
            double without = After(24, 0d), with = After(24, 0d, putMlPerS: 2_000_000);
            Assert.That(with - without, Is.EqualTo(2d).Within(0.2), "2 m³/s");
        }

        [Test]
        public void RainTheDrainsTookDoesNotRunOffAgain()
        {
            double without = After(12, 8d), with = After(12, 8d, drainedMlPerS: 500_000);
            Assert.That(with, Is.LessThan(without));
            Assert.That(with, Is.GreaterThanOrEqualTo(0d));
        }

        [Test]
        public void ASaveKeepsWhatCameInSinceTheLastStep()
        {
            Hours(0, 4, 2d, 1_500_000, 100_000);   // a step at 3 hours, one hour of storm water waiting
            byte[] saved = Saved();
            Hours(4, 5, 2d, 1_500_000, 100_000);
            double played = RiverFlowSession.Current.Reach(0).FlowM3s;

            Open();
            Assert.That(Load(saved, 3), Is.True);
            Assert.That(Saved(), Is.EqualTo(saved));
            Hours(4, 5, 2d, 1_500_000, 100_000);
            Assert.That(RiverFlowSession.Current.Reach(0).FlowM3s, Is.EqualTo(played), "bit for bit as without the save");
        }

        [Test]
        public void AskingTheConsoleForTheFloodsChangesNothing()
        {
            byte[] Floods()
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms)) RiverFloodSession.Write(w);
                return ms.ToArray();
            }

            RiverFloodSession.Reset();
            byte[] before = Floods();
            RiverFloodSession.Describe();
            Assert.That(Floods(), Is.EqualTo(before));
            RiverFloodSession.Reset();
        }

        [Test]
        public void ASaveFromBeforeStormWaterStillReads()
        {
            Hours(0, 4, 2d);
            RiverFlow flow = RiverFlowSession.Current;
            double before = flow.Reach(0).FlowM3s;
            var pending = new RiverWeather();
            pending.Add(1d, 2d, 10d);

            // Layout 2: no storm water between the exchanges and the rivers.
            byte[] old;
            using (var stream = new MemoryStream())
            {
                using var w = new BinaryWriter(stream);
                w.Write(true);
                w.Write(true);
                pending.Write(w);
                w.Write(GameCalendar.MonthNumber(Start));
                w.Write(1);
                w.Write(0);
                w.Write(-0.01);
                flow.Write(w);
                w.Flush();
                old = stream.ToArray();
            }

            Open();
            Assert.That(Load(old, 2), Is.True);
            Assert.That(RiverFlowSession.Current.Reach(0).FlowM3s, Is.EqualTo(before));
            Hours(4, 3, 2d, 1_000_000);
            Assert.That(RiverFlowSession.Current.Reach(0).FlowM3s, Is.GreaterThan(0d), "and plays on");
        }

        static byte[] Saved()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            RiverFlowSession.Write(w);
            w.Flush();
            return stream.ToArray();
        }

        static bool Load(byte[] saved, int version)
        {
            using var r = new BinaryReader(new MemoryStream(saved));
            bool ok = RiverFlowSession.Read(r, version);
            Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length), "all of it is read");
            return ok;
        }
    }
}
