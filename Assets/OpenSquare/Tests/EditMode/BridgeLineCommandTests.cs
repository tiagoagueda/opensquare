using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Utility lines over a bridge that stands or is drawn (#1765), on a real (in-memory) map with a calendar: laid and
    /// taken out as works with a lane closed, over its pieces, through splits, a new design, demolition and a save, and
    /// what flows over it.
    /// </summary>
    public class BridgeLineCommandTests
    {
        /// <summary>Ground at 60 m with a valley 40 m deep centred on the origin.</summary>
        sealed class Valley : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 60f - 40f * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);
        static readonly float3 Middle = new float3(0f, 60f, 0f);

        World m_World;
        GameSetup m_Setup;
        Entity m_Clock;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Bridge Lines Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Valley()), "Valley");
            BridgeUpkeepSession.Reset();
            UtilityRules.Current = null;
            UtilityStatus.Clear();
            m_Clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(m_Clock, SimClock.Create(7, Start));
        }

        [TearDown]
        public void TearDown()
        {
            BridgeUpkeepSession.Reset();
            MapSession.Close();
            RoadEngineering.Reset();
            BridgeRules.Current = null;
            BridgeUpkeep.Current = null;
            m_World.Dispose();
            GameSetup.Current = m_Setup;
            SanitationSession.Reset();
        }

        static CrossSection Bare()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.Default);
            street.Modules.Clear();
            return street;
        }

        Entity Bridge(BridgeStyle style = BridgeStyle.Viaduct, CrossSection section = null)
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), section ?? Bare(),
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(style)), Is.EqualTo(1));
            Entity road = Segments()[0];
            BridgeUpkeepSystem.Step(Em, Start, 0, null, BridgeUpkeep.Current);
            return road;
        }

        List<Entity> Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(all.ToArray());
        }

        BoreLineSet On(Entity segment) => BoreLines.Of(SegmentCrossSection.Read(Em, segment));

        SetBridgeLineCommand Send(BoreLine line, bool on = true)
        {
            var command = new SetBridgeLineCommand(Middle, line, on);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        /// <summary>Moves the calendar on, ends the works that are over and lays the lines they laid.</summary>
        void Pass(int days)
        {
            SimClock c = Em.GetComponentData<SimClock>(m_Clock);
            c.CalendarMs += days * GameCalendar.MsPerDay;
            Em.SetComponentData(m_Clock, c);
            RoadWorksSystem.Run(Em, c.CalendarMs);
            BridgeOperations.FinishLines(Em);
        }

        [Test]
        public void ALineLaidOverABridgeIsWorksWithALaneClosedAndCarriesWhenTheyEnd()
        {
            Entity road = Bridge();
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            List<BridgeOperations.Piece> deck = BridgeOperations.DeckOf(Em, bridge, road);
            Assert.That(SetBridgeLineCommand.Check(Em, bridge, deck, BoreLine.Water, true, false, false, out long cents, out int days), Is.Null);
            Assert.That(cents, Is.EqualTo(BoreLines.ChangeCents(Bare(), BoreLine.Water, true, Em.GetComponentData<RoadSegment>(road).Length, TunnelRules.Current.Lines)), "a tunnel's price");
            Assert.That(days, Is.GreaterThan(0));

            SetBridgeLineCommand sent = Send(BoreLine.Water);
            Assert.That(sent.Applied, Is.True, sent.Refusal);
            Assert.That((sent.CostCents, sent.Days), Is.EqualTo((cents, days)), "what the card showed");
            Assert.That(On(road).Has(BoreLine.Water), Is.False, "it carries nothing yet");
            Assert.That(BridgeOperations.LinesBeingLaid(BridgeOperations.DeckOf(Em, BridgeOperations.BridgeOf(Em, road), road)).Has(BoreLine.Water), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.BridgeLines));
            Assert.That(works.Phased, Is.True, "a lane closed, not the bridge");
            Assert.That(Send(BoreLine.Water).Applied, Is.False, "it is being laid");
            Assert.That(Send(BoreLine.Water, false).Applied, Is.False);

            // Another follows in the same closure.
            SetBridgeLineCommand next = Send(BoreLine.Fibre);
            Assert.That(next.Applied, Is.True, next.Refusal);
            Assert.That(Em.GetComponentData<RoadWorks>(road).DaysLeft(Start), Is.EqualTo(days + next.Days));

            Pass(days + next.Days + 1);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);
            Assert.That(On(road).Has(BoreLine.Water) && On(road).Has(BoreLine.Fibre), Is.True);
            Assert.That(BridgeUpkeepSession.TryGet(road, out BridgeCell state) && state.Works == BridgeWorksKind.None && state.LinesPending == BoreLineSet.None, Is.True);

            Assert.That(Send(BoreLine.Water, false).Applied, Is.True);
            Assert.That(On(road).Has(BoreLine.Water), Is.False, "taken out, it stops at once");
            Assert.That(On(road).Has(BoreLine.Fibre), Is.True);
        }

        [Test]
        public void EveryPieceOfABridgeGetsTheLineAlsoWhenItIsCutDuringTheWorks()
        {
            Bridge();
            SetBridgeLineCommand sent = Send(BoreLine.Water);
            Assert.That(sent.Applied, Is.True, sent.Refusal);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(20f, 0f, 0f), 2f), Is.Not.EqualTo(Entity.Null));
            Assert.That(Segments().Count, Is.EqualTo(2));
            Pass(sent.Days + 1);
            foreach (Entity e in Segments()) Assert.That(On(e).Has(BoreLine.Water), Is.True, "both pieces");
        }

        [Test]
        public void ABridgeRefusesWhatItCannotCarryDrawnOrStanding()
        {
            Entity road = Bridge(BridgeStyle.Girder);
            SetBridgeLineCommand gas = Send(BoreLine.Gas);
            Assert.That(gas.Applied, Is.False);
            Assert.That(gas.Refusal, Is.EqualTo(BridgeLines.Why(BridgeLineProblem.Gas)));
            Assert.That(On(road), Is.EqualTo(BoreLineSet.None));
            Assert.That(Send(BoreLine.Transmission).Refusal, Is.Not.EqualTo(BridgeLines.Why(BridgeLineProblem.Transmission)), "it is large enough");

            RoadPlan plan = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-400, 0, 300), new float3(400, 0, 300)), BoreLines.With(Bare(), BoreLine.Gas, true),
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, shape: new RoadShape(BridgeStyle.Girder) { StartElevation = 20f, EndElevation = 20f });
            Assert.That(plan.Bridges.Count, Is.GreaterThan(0));
            Assert.That(plan.Valid, Is.False, "refused before it is built");
        }

        [Test]
        public void AnotherDesignKeepsTheLinesOrIsRefusedForThem()
        {
            Entity road = Bridge(BridgeStyle.Viaduct, BoreLines.With(BoreLines.With(Bare(), BoreLine.Gas, true), BoreLine.Water, true));
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            BridgeQuote box = BridgeOperations.Quote(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Girder });
            Assert.That(box.Refusal, Does.StartWith(BridgeLines.Why(BridgeLineProblem.Gas)));
            BridgeQuote arch = BridgeOperations.Quote(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch });
            Assume.That(arch.Refusal, Is.Null);
            var order = new OrderBridgeWorksCommand(Middle, new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch });
            order.Apply(Em, 1);
            Assert.That(order.Applied, Is.True, order.Refusal);
            Assert.That(BridgeOperations.LinesCut(Em, road), Is.False, "the works begin the next day");
            BridgeUpkeepSystem.Step(Em, Start + GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current);
            Assert.That(BridgeOperations.BridgeOf(Em, road).Type, Is.EqualTo(BridgeType.Arch));
            Assert.That(On(road).Has(BoreLine.Gas) && On(road).Has(BoreLine.Water), Is.True, "the new bridge has them");
            Assert.That(BridgeOperations.LinesCut(Em, road), Is.True, "nothing flows while it is built");
            Em.RemoveComponent<RoadWorks>(road);
            Assert.That(BridgeOperations.LinesCut(Em, road), Is.False);
        }

        [Test]
        public void ABridgeComingDownTakesNoMoreLines()
        {
            Entity road = Bridge();
            Assert.That(BridgeOperations.StartDemolition(Em, road, 30), Is.True);
            Assert.That(Send(BoreLine.Water).Applied, Is.False);
            Assert.That(BridgeOperations.LinesCut(Em, road), Is.True);
        }

        [Test]
        public void ARebuildOfTheRoadLeavesTheBridgesLines()
        {
            Entity road = Bridge(section: BoreLines.With(Bare(), BoreLine.Water, true));
            var bare = new SetCrossSectionCommand(Middle, Bare(), TerraformContext.Game);
            bare.Apply(Em, 1);
            Assert.That(On(road).Has(BoreLine.Water), Is.True, "taking it out is works, ordered on the card");
        }

        [Test]
        public void EachDeckHasLinesOfItsOwn()
        {
            Entity road = Bridge();
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current));
            new AddStructureDeckCommand(Middle, rail, StructureLevel.Beside, false, TerraformContext.Game).Apply(Em, 1);
            List<Entity> decks = BridgeOperations.DecksOn(Em, road);
            Assert.That(decks.Count, Is.EqualTo(1));
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            Assert.That(BridgeOperations.DeckOf(Em, bridge, road).Exists(p => p.Segment == decks[0]), Is.False);
            Assert.That(BridgeOperations.DeckOf(Em, bridge, decks[0]).Count, Is.EqualTo(1));
        }

        [Test]
        public void LinesBeingLaidAreSavedAndLoaded()
        {
            Entity road = Bridge();
            Assert.That(Send(BoreLine.Water).Applied, Is.True);
            var sections = new SaveSection[] { new RoadSaveSection(), new BridgeUpkeepSaveSection() };
            List<SaveChunk> saved = WorldSaver.Capture(Em, sections, new List<string>());
            using var other = new World("Bridge Lines Loaded World");
            WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
            Assert.That(BridgeUpkeepSession.Cells.Count, Is.EqualTo(1));
            foreach (BridgeCell read in BridgeUpkeepSession.Cells.Values)
            {
                Assert.That(read.LinesPending, Is.EqualTo(BoreLineSet.None.With(BoreLine.Water)));
                Assert.That(read.Works, Is.EqualTo(BridgeWorksKind.Lines));
            }
        }

        [Test]
        public void WaterFlowsOverTheBridgeUntilItIsBeingTakenDown()
        {
            UtilitySystem system = m_World.CreateSystemManaged<UtilitySystem>();
            Entity road = Bridge(section: BoreLines.With(Bare(), BoreLine.Water, true));
            void Apply(ISimCommand command) => command.Apply(Em, 0);
            Apply(new PlaceUtilityFacilityCommand("water.bulk_connection", new float3(-450, 0, 60), 0f, editor: true));
            Apply(new BuildUtilityLineCommand("water.pipe_300", new float3(-450, 0, 60), new float3(-400, 0, 0), editor: true));
            var place = new PlaceUtilityFacilityCommand("demand.homes", new float3(385, 0, 25), 0f, editor: true);
            Apply(place);
            Assume.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            system.SolveNow();
            Assert.That(Em.GetComponentData<UtilityService>(place.Placed).Water, Is.EqualTo(WaterService.Ok), "from the other side of the valley");

            Assert.That(BridgeOperations.StartDemolition(Em, road, 30), Is.True);
            system.SolveNow();
            Assert.That(Em.GetComponentData<UtilityService>(place.Placed).Water, Is.Not.EqualTo(WaterService.Ok), "the main is cut");
        }

        [Test]
        public void ABridgeThatMayCarryHalfStaysHalfClosedWhileALineIsLaid()
        {
            CrossSection avenue = RoadPresets.Get(RoadPresets.Avenue).Clone();
            avenue.Modules.Clear();
            Entity road = Bridge(section: avenue);
            var limit = new OrderBridgeWorksCommand(Middle, new BridgeOrder { Kind = BridgeOrderKind.Limit, Limit = BridgeLimit.Half });
            limit.Apply(Em, 1);
            Assert.That(limit.Applied, Is.True);
            SetBridgeLineCommand sent = Send(BoreLine.Water);
            Assert.That(sent.Applied, Is.True, sent.Refusal);
            CrossSection section = SegmentCrossSection.Read(Em, road);
            bool[] worked = RoadWorksSystem.ClosedStrips(section, Em.GetComponentData<RoadWorks>(road));
            var closures = new Dictionary<Entity, bool[]> { [road] = worked };
            BridgeOperations.AddClosures(Em, closures);
            int open = 0, all = 0;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type != LaneType.Driving) continue;
                all++;
                open += closures[road][i] ? 0 : 1;
                Assert.That(!worked[i] || closures[road][i], Is.True, "the lane worked in is closed");
            }

            Assert.That(open, Is.EqualTo(all / 2));
        }
    }
}
