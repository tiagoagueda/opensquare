using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A peer's commands with bounds of their own, as a modified client sends
    /// them (issues #1044, #1050, #1055): refused alike on every machine, and
    /// what an older build stored still loads and runs.
    /// </summary>
    public class CommandBoundsTests
    {
        /// <summary>The bytes a modified client sends: the wire layout without the command's own bounds.</summary>
        static byte[] Raw(ISimCommand command) => new WireCodec(CommandCodec.Schema, CommandCodec.Limits).Encode(command);

        static void AssertRefusedOnTheWire(ISimCommand command, string what)
        {
            byte[] bytes = Raw(command);
            Assert.That(() => CommandCodec.Decode(bytes), Throws.TypeOf<CommandCodecException>(), what);
            Assert.That(() => CommandCodec.Encode(command), Throws.TypeOf<CommandCodecException>(), what + ": not sent either");
        }

        // ---- issue #1044: the traffic detail mode ----

        [Test]
        public void AnUndefinedTrafficDetailModeIsRefused()
        {
            var flag = new SetTrafficDetailCommand((DetailMode)0x80);
            Assert.That(flag.Validate(), Is.Not.Null);
            AssertRefusedOnTheWire(flag, "the views-saved flag as a mode");
            AssertRefusedOnTheWire(new SetTrafficDetailCommand((DetailMode)7), "a mode the game does not name");
            AssertRefusedOnTheWire(new SetTrafficDetailCommand(DetailMode.Area, new float4(0, 0, 1e30f, 0)), "an area off any map");

            Assert.That(new SetTrafficDetailCommand(DetailMode.Views).Validate(), Is.Null);
            Assert.That(new SetTrafficDetailCommand(DetailMode.Area, new float4(-200, -200, 200, 200)).Validate(), Is.Null);
            Assert.That(CommandPermissions.ChangesRules.ContainsKey(nameof(SetTrafficDetailCommand)), Is.True,
                "the console's setting for the whole city: a co-op player without game.roles may not give it");
        }

        static byte[] Bytes(TrafficSim sim)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            sim.WriteState(w);
            w.Flush();
            return stream.ToArray();
        }

        [Test]
        public void TrafficWithAnUndefinedDetailModeStillSavesAndLoads()
        {
            TrafficNetwork network = GridNetwork.Build(new GridNetwork.Options());
            var sim = new TrafficSim(network);
            sim.SetDetail((DetailMode)0x80, default); // what a peer's command set before the fix, with no views stored
            byte[] saved = Bytes(sim);

            using var r = new BinaryReader(new MemoryStream(saved));
            TrafficSim back = null;
            Assert.That(() => { back = TrafficSim.ReadState(r, network); }, Throws.Nothing, "the save loads");
            Assert.That(back.Detail, Is.EqualTo(DetailMode.Everything));
        }

        // ---- issue #1050: the terraform brush ----

        [Test]
        public void AMapWideTerraformBrushIsRefused()
        {
            var huge = new TerraformCommand(new TerraformBrush
            {
                Centre = float2.zero, Radius = 1e7f, Strength = 1e-4f, Operation = TerraformOperation.Raise, DetailSpacing = 1,
            }, TerraformContext.Game);
            Assert.That(huge.Validate(), Does.Contain("Radius"));
            AssertRefusedOnTheWire(huge, "a brush wider than the map");

            TerraformBrush Usual() => new TerraformBrush
            {
                Centre = new float2(100, 200), Radius = TerraformCommand.MaxRadius, Strength = 0.5f, Operation = TerraformOperation.Raise,
            };

            TerraformBrush b = Usual();
            b.DetailSpacing = 3;
            AssertRefusedOnTheWire(new TerraformCommand(b, TerraformContext.Game), "a detail spacing the map has not");
            b = Usual();
            b.Operation = (TerraformOperation)99;
            AssertRefusedOnTheWire(new TerraformCommand(b, TerraformContext.Game), "an operation the game does not name");
            b = Usual();
            b.Strength = 1e9f;
            AssertRefusedOnTheWire(new TerraformCommand(b, TerraformContext.Game), "a strength no tool gives");
            b = Usual();
            b.Operation = TerraformOperation.Flatten;
            b.TargetHeight = 1e30f;
            AssertRefusedOnTheWire(new TerraformCommand(b, TerraformContext.Game), "a height off any map");
            b = Usual();
            b.Centre = new float2(-1e9f, 0);
            AssertRefusedOnTheWire(new TerraformCommand(b, TerraformContext.Game), "a centre off any map");

            b = Usual();
            Assert.That(new TerraformCommand(b, TerraformContext.Game).Validate(), Is.Null, "the tool's largest brush");
            AssertRefusedOnTheWire(new TerraformCommand(b, TerraformContext.Game, stroke: -1), "a stroke numbered below 0");
            Assert.That(((TerraformCommand)CommandCodec.Decode(CommandCodec.Encode(new TerraformCommand(b, TerraformContext.Game, stroke: 41)))).Stroke, Is.EqualTo(41), "every machine counts the same stroke");
            b.DetailSpacing = 2;
            b.Radius = 16f;
            Assert.That(new TerraformCommand(b, TerraformContext.Game).Validate(), Is.Null, "a small brush on the detail layer");
        }

        // ---- issue #1810: walls and canals ----

        [Test]
        public void AWallOrCanalNoToolDrawsIsRefused()
        {
            float2[] line = { new float2(100, 100), new float2(300, 100) };
            BuildWallCommand Wall(float2[] at, float top, float band) =>
                new BuildWallCommand(WallKind.Retaining, at, top, 1f, RetainingType.Cantilever, true, band);

            BuildWallCommand wide = Wall(line, 4f, 1e9f);
            Assert.That(wide.Validate(), Does.Contain("Band"));
            Assert.That(wide.PlacesIn(default), Is.Empty);
            AssertRefusedOnTheWire(wide, "a band that levels the map");
            AssertRefusedOnTheWire(Wall(line, 1e30f, 16f), "a crest off any map");
            AssertRefusedOnTheWire(Wall(new[] { new float2(0, 0), new float2(1e6f, 0) }, 4f, 16f), "a wall across a country");
            AssertRefusedOnTheWire(new BuildWallCommand((WallKind)99, line, 4f), "a kind of wall the game does not name");
            AssertRefusedOnTheWire(new DigCanalCommand(new[] { new float2(0, 0), new float2(1e6f, 0) }, new[] { 10f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage),
                "a canal across a country");

            Assert.That(Wall(line, 4f, 16f).Validate(), Is.Null, "what the tool draws");
            Assert.That(new BuildWallCommand(WallKind.Quay, line, float.NaN, 6f).Validate(), Is.Null, "a quay at its usual height");
            var canal = new DigCanalCommand(line, new[] { 1e9f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage);
            Assert.That(canal.Validate(), Is.Null, "its constructor keeps the width to the limits");
            Assert.That(canal.PlacesIn(default), Has.Member(new float2(100, 100 + WaterworksDesign.MaxCanalWidthM * 0.5f)), "the banks are asked about too");
            Assert.That(Wall(line, 4f, 16f).PlacesIn(default), Has.Member(new float2(300, 84)), "and the band's edges");
        }

        // ---- issue #1055: a bus line's timetable ----

        static readonly FieldInfo s_Periods = typeof(Timetable).GetField("m_Periods", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>A timetable as the codec fills it from a peer's bytes: its day lists set directly, never through SetPeriods.</summary>
        static Timetable Decoded(List<ServicePeriod> weekday)
        {
            var t = new Timetable();
            var days = (List<ServicePeriod>[])s_Periods.GetValue(t);
            days[0] = weekday;
            return t;
        }

        [Test]
        public void ABusLineTimetableWithInconsistentPeriodsIsRefused()
        {
            using var world = new World("timetable bounds");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(typeof(BusLine));
            em.SetComponentData(e, new BusLine { Number = 4, Buses = 2 });

            Timetable empty = Decoded(new List<ServicePeriod> { new ServicePeriod(600, 600, 600) });
            Assert.That(TransportEditor.TimetableProblem(empty), Is.Not.Null);
            Assert.That(TransportEditor.SetLineTimetable(em, 4, empty), Is.Not.Null, "a period that ends as it starts");
            Assert.That(em.HasBuffer<BusLinePeriod>(e), Is.False, "nothing stored");

            Timetable overlapping = Decoded(new List<ServicePeriod> { new ServicePeriod(600, 700, 600), new ServicePeriod(650, 800, 600) });
            Assert.That(TransportEditor.SetLineTimetable(em, 4, overlapping), Is.Not.Null, "periods that overlap");
            Assert.That(TransportEditor.SetLineTimetable(em, 4, Decoded(null)), Is.Not.Null, "a day's list missing");
            var many = new List<ServicePeriod>();
            for (int i = 0; i < 1000; i++) many.Add(new ServicePeriod(i, i + 1, 600));
            Assert.That(TransportEditor.SetLineTimetable(em, 4, Decoded(many)), Is.Not.Null, "more periods than a day has half hours");
            Assert.That(em.HasBuffer<BusLinePeriod>(e), Is.False, "nothing stored");

            Assert.That(TransportEditor.SetLineTimetable(em, 4, Timetable.UrbanDefault()), Is.Null);
            Assert.That(TransportEditor.SetLineTimetable(em, 4, Timetable.DayAndNight()), Is.Null);
            Assert.That(TransportEditor.SetLineTimetable(em, 4, null), Is.Null, "back to the standard timetable");
        }

        [Test]
        public void StoredPeriodsThatMakeNoTimetableRunAsStandard()
        {
            using var world = new World("timetable stored");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(typeof(BusLine));
            em.SetComponentData(e, new BusLine { Number = 4, Buses = 2 });
            DynamicBuffer<BusLinePeriod> stored = em.AddBuffer<BusLinePeriod>(e);
            stored.Add(new BusLinePeriod { Day = 0, StartMinute = 600, EndMinute = 600, HeadwaySeconds = 600 }); // what an older build stored

            Timetable shown = null;
            Assert.That(() => { shown = TransportEditor.TimetableOf(em, e, em.GetComponentData<BusLine>(e)); }, Throws.Nothing,
                "the transport system reads it on every tick");
            Assert.That(shown.SameAs(Timetable.UrbanDefault()), Is.True);
        }

        // ---- issue #1076: a ferry line's timetable ----

        [Test]
        public void AFerryTimetableIsCheckedLikeABusLinesAndSailsFiveMinutesApart()
        {
            using var world = new World("ferry timetable bounds");
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity(typeof(FerryLine));
            em.SetComponentData(e, new FerryLine { Number = 3, Type = FerryCatalog.Passenger });

            var hostile = new SetFerryTimetableCommand(3, Decoded(new List<ServicePeriod> { new ServicePeriod(600, 600, 600) }));
            hostile.Apply(em, 1);
            Assert.That(hostile.Done, Is.False);
            Assert.That(hostile.Reason, Is.Not.Null, "a period that ends as it starts, with a reason for the pointer");
            Assert.That(em.HasBuffer<BusLinePeriod>(e), Is.False, "nothing stored");

            var rushed = new SetFerryTimetableCommand(3, Timetable.Every(60));
            rushed.Apply(em, 2);
            Assert.That(rushed.Reason, Does.Contain("5 minutes"));
            Assert.That(em.HasBuffer<BusLinePeriod>(e), Is.False, "nothing stored");

            var many = new List<ServicePeriod>();
            for (int i = 0; i < 1000; i++) many.Add(new ServicePeriod(i, i + 1, 600));
            Assert.That(FerryEditor.TimetableProblem(Decoded(many)), Is.Not.Null, "more periods than a day has half hours");
            Assert.That(FerryEditor.SetTimetableReason(em, 99, null), Is.Not.Null, "no such line");

            var fair = new SetFerryTimetableCommand(3, Timetable.Every(10 * 60));
            fair.Apply(em, 3);
            Assert.That(fair.Reason, Is.Null);
            Assert.That(fair.Done, Is.True);
            Assert.That(em.HasBuffer<BusLinePeriod>(e), Is.True);
        }
    }
}
