using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The digging of a funicular's tunnel, and the works on its entrances and utility lines, follow the game's construction
    /// speed when it changes and end with the instant-construction cheat (#1765), as those of canal bridges do.
    /// </summary>
    public class LineTunnelWorksEcsTests
    {
        sealed class Climb : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    float x = map.Min.x + gi * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = x < -100f ? 40f : x < 0f ? 40f + (x + 100f) * 0.36f : x < 292f ? 76f + x * 0.55f : math.min(160f, 40f + (x + 100f) * 120f / 430f);
                }
            }

            public void Dispose()
            {
            }
        }

        const ulong Tick = 100;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        World m_World;
        Entity m_Clock;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Line Tunnel Works Test World");
            m_Clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(m_Clock, SimClock.Create(7, Start));
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 1024f, 4f), new Climb()), "Climb");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        Entity Funicular(bool editor)
        {
            Entity line = FunicularLines.Place(Em, Funiculars.Type("funicular.hill"), new float3(-100, 0, 0), new float3(330, 0, 0), null, new FunicularDig { Tunnel = true }, default, 0, editor,
                out string reason, out _);
            Assert.That(reason, Is.Null);
            return line;
        }

        LineTunnelState State(Entity line) => Em.GetComponentData<LineTunnelState>(line);

        static void Brisk(EntityManager em) => new SetConstructionSpeedCommand(ConstructionSpeed.Brisk).Apply(em, Tick);

        /// <summary>Moves the calendar on and ends what is due.</summary>
        void After(long ms)
        {
            SimClock clock = Em.GetComponentData<SimClock>(m_Clock);
            clock.CalendarMs += ms;
            Em.SetComponentData(m_Clock, clock);
            LineTunnelSystem.Open(Em, clock);
            LineTunnels.Work(Em, clock);
        }

        [Test]
        public void TheDiggingFollowsTheConstructionSpeed()
        {
            Entity line = Funicular(editor: false);
            int days = State(line).WorksDays;
            Assert.That(days, Is.GreaterThan(20));
            After(days / 2 * GameCalendar.MsPerDay);
            Brisk(Em);
            int brisk = ConstructionSpeeds.Days(days, ConstructionSpeed.Brisk);
            Assert.That(State(line).WorksDays, Is.EqualTo(brisk));
            long left = State(line).OpensMs - (Start + days / 2 * GameCalendar.MsPerDay);
            Assert.That(left / (double)GameCalendar.MsPerDay, Is.EqualTo(brisk * 0.5).Within(1.0), "half was done and half is left");
            After(left - 1);
            Assert.That(LineTunnels.UnderConstruction(Em, line), Is.True);
            After(1);
            Assert.That(LineTunnels.UnderConstruction(Em, line), Is.False);

            // Done: a change of speed starts nothing again.
            new SetConstructionSpeedCommand(ConstructionSpeed.Realistic).Apply(Em, Tick);
            Assert.That(LineTunnels.UnderConstruction(Em, line), Is.False);
        }

        /// <summary>A standing tunnel with a new entrance being built and a cable being laid through it.</summary>
        LineTunnels.Tunnel WithWorks(out int entrance, out int laying)
        {
            Entity line = Funicular(editor: true);
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(Em, line)[0];
            var command = new SetLineTunnelEntranceCommand(t.B, t.PortalB == TunnelPortalKind.Arch ? TunnelPortalKind.Headwall : TunnelPortalKind.Arch);
            command.Apply(Em, 0);
            Assert.That(command.Refusal, Is.Null);
            entrance = command.Days;
            Assert.That(LineTunnels.PriceLine(Em, t, BoreLine.LowVoltage, true, out _, out laying, out BoreLineWorks works), Is.Null);
            LineTunnels.SetLine(Em, t, BoreLine.LowVoltage, true, laying, works, TerraformContext.Game);
            Assert.That((LineTunnels.EntranceDaysLeft(Em, t, true), LineTunnels.LineDaysLeft(Em, t, BoreLine.LowVoltage)), Is.EqualTo((entrance, laying)));
            Assert.That(LineTunnels.Shut(Em, line), Is.True);
            return LineTunnels.TunnelsOf(Em, line)[0];
        }

        [Test]
        public void EntrancesAndLinesFollowTheConstructionSpeed()
        {
            LineTunnels.Tunnel t = WithWorks(out int entrance, out int laying);
            TunnelPortalKind before = t.PortalB;
            Brisk(Em);
            Assert.That(LineTunnels.EntranceDaysLeft(Em, t, true), Is.EqualTo(ConstructionSpeeds.Days(entrance, ConstructionSpeed.Brisk)));
            Assert.That(LineTunnels.LineDaysLeft(Em, t, BoreLine.LowVoltage), Is.EqualTo(ConstructionSpeeds.Days(laying, ConstructionSpeed.Brisk)));
            After(math.max(entrance, laying) * GameCalendar.MsPerDay / 5);
            t = LineTunnels.TunnelsOf(Em, t.Line)[0];
            Assert.That(t.PortalB, Is.Not.EqualTo(before));
            Assert.That(LineTunnels.LinesOf(Em, t).Has(BoreLine.LowVoltage), Is.True);
            Assert.That(LineTunnels.Shut(Em, t.Line), Is.False);
        }

        [Test]
        public void EverythingIsDoneOnceBuildingIsInstant()
        {
            var system = m_World.CreateSystemManaged<LineTunnelSystem>();
            LineTunnels.Tunnel t = WithWorks(out _, out _);
            TunnelPortalKind before = t.PortalB;
            LineTunnelState digging = State(t.Line);
            (digging.WorksStartMs, digging.WorksDays) = (Start, 400);
            Em.SetComponentData(t.Line, digging);   // and the tunnel itself still being dug
            system.Update();
            Assert.That(LineTunnels.UnderConstruction(Em, t.Line), Is.True, "not yet");

            GameSetup.Current = new GameSetup { Cheats = Cheats.InstantConstruction };
            system.Update();
            Assert.That(LineTunnels.UnderConstruction(Em, t.Line), Is.False);
            Assert.That(LineTunnels.Shut(Em, t.Line), Is.False);
            t = LineTunnels.TunnelsOf(Em, t.Line)[0];
            Assert.That(t.PortalB, Is.Not.EqualTo(before));
            Assert.That(LineTunnels.LinesOf(Em, t).Has(BoreLine.LowVoltage), Is.True);
            Assert.That(LineTunnels.LinesBeingLaid(Em, t), Is.EqualTo(BoreLineSet.None));
        }
    }
}
