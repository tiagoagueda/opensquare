using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lines with both ends beyond the map (#1414) as the player keeps them: opened, changed and saved
    /// (TransportEditor.ThroughLines.cs), and their command. Their trains are in ThroughLineRunTests.
    /// </summary>
    public class ThroughLineEditTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("lines through the map");

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        const float HalfMap = 1024f;
        static readonly float3 West = new float3(-HalfMap + 4f, 0f, 0f), East = new float3(HalfMap - 4f, 0f, 0f);

        /// <summary>A map with a double-track main line from its west edge to its east one.</summary>
        void MapWithRailway()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2 * HalfMap, 2 * HalfMap, 8f), new FlatHeightSource(10f)), "Flat");
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(West, East), section, TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
        }

        Entity Open(TransitMode mode, out string reason, float3[] stops = null, int trains = 3, float3? far = null) =>
            TransportEditor.AddThroughLine(Em, West, far ?? East, stops ?? new float3[0], mode, null, null, null, trains, 0, 200, 15f, true, out reason);

        [Test]
        public void AGoodsLineTakesNoOtherTrains()
        {
            MapWithRailway();
            BusLine goods = Em.GetComponentData<BusLine>(Open(TransitMode.Freight, out _)), people = Em.GetComponentData<BusLine>(Open(TransitMode.HeavyRail, out _));
            string refusal = TransportEditor.SetLineMix(Em, goods.Number, new[] { (people.VehicleTypeId, 1) });
            Assert.That(refusal, Does.Contain("goods line keeps its train"));
            Assert.That(TransportEditor.SetLineMix(Em, goods.Number, null), Is.EqualTo(refusal));
            Assert.That(TransportEditor.SetLineMix(Em, people.Number, null), Is.Null, "a passenger line may");
        }

        [Test]
        public void WhileItDoesNotRunItIsDrawnFromEdgeToEdge()
        {
            MapWithRailway();
            BusLine line = Em.GetComponentData<BusLine>(Open(TransitMode.HeavyRail, out _));
            Assert.That(TransportEditor.StraightPath(line, new float3[0]).Select(p => p.xz), Is.EqualTo(new[] { line.NearAt, line.OutsideAt }));
            float3 stop = new float3(5f, 10f, 6f);
            List<float3> path = TransportEditor.StraightPath(line, new[] { stop });
            Assert.That(path.Count, Is.EqualTo(3));
            Assert.That(path[1], Is.EqualTo(stop));
            Assert.That(path[0].y, Is.EqualTo(10f).Within(0.5f), "on the ground");

            var inTown = new BusLine { Shape = (byte)LineShape.Loop };
            var stops = new[] { float3.zero, stop, new float3(9f, 0f, 9f) };
            Assert.That(TransportEditor.StraightPath(inTown, stops), Is.EqualTo(stops.Append(stops[0])), "round the loop");
        }

        [Test]
        public void ALineIsOpenedBetweenTwoRailwayEnds()
        {
            MapWithRailway();
            Entity goods = Open(TransitMode.Freight, out string reason);
            Assert.That(reason, Is.Null);
            BusLine line = Em.GetComponentData<BusLine>(goods);
            Assert.That(line.IsThrough, Is.True);
            Assert.That(TransportEditor.IsThroughFreight(line), Is.True);
            Assert.That(line.Depot, Is.EqualTo(Entity.Null));
            Assert.That(line.OperatorId, Is.EqualTo(ThroughLines.FreightOperator));
            Assert.That(line.NearKm, Is.EqualTo(RailFreight.OutsideKm), "the usual distance");
            Assert.That(line.OutsideKm, Is.EqualTo(200));
            Assert.That(line.NearAt.x, Is.LessThan(-900f));
            Assert.That(line.OutsideAt.x, Is.GreaterThan(900f));
            Assert.That(TransportEditor.NearPoint(Em, line), Is.EqualTo((float2?)line.NearAt));

            Entity people = Open(TransitMode.HeavyRail, out reason);
            Assert.That(reason, Is.Null);
            Assert.That(Em.GetComponentData<BusLine>(people).Number, Is.Not.EqualTo(line.Number));

            Assert.That(Open(TransitMode.HeavyRail, out reason, far: West), Is.EqualTo(Entity.Null), "in and out at one end");
            Assert.That(reason, Is.Not.Null);
            Assert.That(Open(TransitMode.HeavyRail, out reason, far: float3.zero), Is.EqualTo(Entity.Null), "no railway end there");
            Assert.That(reason, Is.Not.Null);
            Assert.That(Open(TransitMode.Metro, out reason), Is.EqualTo(Entity.Null));
            Assert.That(reason, Is.Not.Null);
            Assert.That(Open(TransitMode.Freight, out reason, trains: ThroughLines.MaxTrains + 1), Is.EqualTo(Entity.Null));
            Assert.That(reason, Is.Not.Null);
            Assert.That(Open(TransitMode.Freight, out reason, new[] { float3.zero }), Is.EqualTo(Entity.Null), "goods trains call nowhere");
            Assert.That(reason, Is.Not.Null);
        }

        [Test]
        public void AStationInTheMiddleIsServedAtAPlatformEachWayAndMayBeTakenOffAgain()
        {
            MapWithRailway();
            var platforms = new List<Entity>();
            foreach (sbyte side in new sbyte[] { -1, 1 })
            {
                var draw = new DrawPlatformCommand(float3.zero, 800f, 1_200f, side, 8f);
                draw.Apply(Em, 0);
                Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
                platforms.Add(draw.Platform);
            }

            float3 at = LinePlatforms.PositionOf(Em, Em.GetComponentData<Platform>(platforms[0]).Station);
            Entity line = Open(TransitMode.HeavyRail, out string reason, new[] { at });
            Assert.That(reason, Is.Null);
            int number = Em.GetComponentData<BusLine>(line).Number;
            Assert.That(Em.GetBuffer<BusLineStop>(line).Length, Is.EqualTo(1));
            LineCall call = Em.GetBuffer<LineCall>(line)[0];
            Assert.That(call.Platform, Is.Not.EqualTo(Entity.Null));
            Assert.That(call.PlatformBack, Is.Not.EqualTo(Entity.Null), "the other track's on the way back: one call is no end of the line");
            Assert.That(call.PlatformBack, Is.Not.EqualTo(call.Platform));

            Assert.That(TransportEditor.SetLineStops(Em, number, new float3[0], 1f), Is.Null, "through without a stop");
            Assert.That(Em.GetBuffer<BusLineStop>(line).Length, Is.Zero);
            Assert.That(TransportEditor.SetLineStops(Em, number, new[] { at }, 1f), Is.Null, "and with it again");
        }

        [Test]
        public void ALineThroughTheMapIsChangedAsOne()
        {
            MapWithRailway();
            Entity goods = Open(TransitMode.Freight, out _), people = Open(TransitMode.HeavyRail, out _);
            BusLine Of(Entity e) => Em.GetComponentData<BusLine>(e);
            int number = Of(goods).Number, other = Of(people).Number;

            Assert.That(TransportEditor.SetLineBuses(Em, number, 12), Is.Null, "no depot's bays limit it");
            Assert.That(Of(goods).Buses, Is.EqualTo(12));
            Assert.That(TransportEditor.SetLineBuses(Em, number, ThroughLines.MaxTrains + 1), Is.Not.Null);
            Assert.That(TransportEditor.SetLineBuses(Em, number, 0), Is.Not.Null);

            Assert.That(TransportEditor.SetLineOutside(Em, number, West, 90, near: true), Is.Null);
            Assert.That(Of(goods).NearKm, Is.EqualTo(90));
            Assert.That(Of(goods).OutsideKm, Is.EqualTo(200), "the other end stays");
            Assert.That(TransportEditor.SetLineOutside(Em, number, West), Is.Not.Null, "both ends at one place");
            Assert.That(TransportEditor.SetLineOutside(Em, number, null), Is.Not.Null, "it has no town to stay in");

            Assert.That(TransportEditor.SetLineService(Em, number, null, null, TransitOperator.MunicipalId, null, null), Is.Not.Null, "its railway is beyond the map");
            Assert.That(TransportEditor.SetLineService(Em, number, null, null, null, 60, 120), Is.Null, "how often is the player's");
            Assert.That(TransportEditor.SetLineService(Em, other, LineShape.Loop, null, null, null, null), Is.Not.Null);
            Assert.That(TransportEditor.SetLineService(Em, other, null, null, ThroughLines.FreightOperator, null, null), Is.Not.Null);
            Assert.That(TransportEditor.SetLineStops(Em, number, new[] { float3.zero }, 15f), Is.Not.Null);
        }

        [Test]
        public void ItsEndsAndItsTrainAreSavedAndAnOlderSaveOpensAsBefore()
        {
            MapWithRailway();
            Entity goods = Open(TransitMode.Freight, out _);
            Em.AddComponentData(goods, new FreightYardTrain { Locomotive = "someone.trains/loco", Wagons = "someone.trains/wagon" });
            BusLine saved = Em.GetComponentData<BusLine>(goods);
            var sections = new SaveSection[] { new RoadSaveSection(), new JunctionSaveSection(), new TransportSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, warnings);
            using (var world = new World("loaded lines through the map"))
            {
                WorldSaver.Restore(world.EntityManager, chunks, sections, warnings);
                Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
                (Entity e, BusLine line) = TransportEditor.Lines(world.EntityManager).Single();
                Assert.That(line.NearAt, Is.EqualTo(saved.NearAt));
                Assert.That(line.NearKm, Is.EqualTo(saved.NearKm));
                Assert.That(line.OutsideAt, Is.EqualTo(saved.OutsideAt));
                Assert.That(line.OutsideKm, Is.EqualTo(saved.OutsideKm));
                Assert.That(world.EntityManager.GetComponentData<FreightYardTrain>(e).Wagons.ToString(), Is.EqualTo("someone.trains/wagon"));
                Assert.That(WorldSaver.StateHash(world.EntityManager, sections), Is.EqualTo(WorldSaver.StateHash(Em, sections)));
            }

            // Version 19 ends where the lines through the map begin: without any, 20 is that and a count of none.
            BusLine plain = saved;
            plain.NearKm = 0;
            Em.SetComponentData(goods, plain);
            Em.RemoveComponent<FreightYardTrain>(goods);
            List<SaveChunk> older = WorldSaver.Capture(Em, sections, warnings);
            int at = older.FindIndex(c => c.Id == "transport.facilities");
            Assert.That(older[at].Version, Is.EqualTo(20));
            older[at] = new SaveChunk(older[at].Id, 19, older[at].Data.Take(older[at].Data.Length - 4).ToArray());
            using (var world = new World("an older game's lines"))
            {
                WorldSaver.Restore(world.EntityManager, older, sections, warnings);
                Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
                BusLine line = TransportEditor.Lines(world.EntityManager).Single().line;
                Assert.That(line.IsThrough, Is.False);
                Assert.That(line.OutsideKm, Is.EqualTo(saved.OutsideKm));
            }
        }

        [Test]
        public void TheCommandKeepsToItsLimitsAndComesBackFromAProposal()
        {
            AddThroughLineCommand Command(int trains = 4, string locomotive = null, string wagons = null, float3? near = null) =>
                new AddThroughLineCommand(near ?? West, East, new[] { float3.zero }, TransitMode.HighSpeedRail, trains, 80, 300, "type", locomotive, wagons, 4f, editor: false);

            Assert.That(Command().Validate(), Is.Null);
            Assert.That(Command(trains: 0).Validate(), Is.Not.Null);
            Assert.That(Command(trains: ThroughLines.MaxTrains + 1).Validate(), Is.Not.Null);
            Assert.That(Command(locomotive: "a.b/c").Validate(), Is.Not.Null, "both or neither");
            Assert.That(Command(near: new float3(float.NaN, 0f, 0f)).Validate(), Is.Not.Null);

            AddThroughLineCommand sent = Command(locomotive: "a.b/c", wagons: "a.b/d").AsApproved();
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) sent.WritePayload(w);
            ms.Position = 0;
            System.Reflection.MethodInfo reader = typeof(AddThroughLineCommand).GetMethod("ReadPayload", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            using var r = new BinaryReader(ms);
            var back = (AddThroughLineCommand)reader.Invoke(null, new object[] { r });
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That(back.Near, Is.EqualTo(sent.Near));
            Assert.That(back.Far, Is.EqualTo(sent.Far));
            Assert.That(back.Stops, Is.EqualTo(sent.Stops));
            Assert.That(back.Kind, Is.EqualTo(TransitMode.HighSpeedRail));
            Assert.That((back.VehicleType, back.Locomotive, back.Wagons, back.Trains, back.NearKm, back.FarKm), Is.EqualTo(("type", "a.b/c", "a.b/d", 4, 80, 300)));
            Assert.That(back.Approved, Is.True);
        }
    }
}
