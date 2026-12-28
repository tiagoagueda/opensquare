using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A path's level crossing taken over on a bridge, and paths drawn freehand over a road (#1765), on flat ground.</summary>
    public class CrossingBridgeTests
    {
        sealed class Level : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int i = 0; i < heights.Length; i++) heights[i] = 20f;
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;
        MunicipalBudget m_Budget;
        double m_Roads, m_Ground;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Crossing Bridge Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Level()), "Level");
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            m_Budget.Receive("grants:test", 100_000_000_00);
            m_Roads = GameSession.RoadSpent;
            m_Ground = GameSession.TerraformSpent;
        }

        [TearDown]
        public void TearDown()
        {
            GameSession.RoadSpent = m_Roads;
            GameSession.TerraformSpent = m_Ground;
            UtilityRules.Current = null;
            EconomySession.Reset();
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        void Build(float2 a, float2 b, string preset)
        {
            var road = new BuildRoadCommand(Bezier3.Line(new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y)), TerraformContext.Game, RoadPresets.Get(preset));
            road.Apply(Em, 1);
            Assert.That(road.SegmentsCreated, Is.GreaterThan(0), road.Reason);
        }

        void Build(float2 a, float2 b, CrossSection section) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));

        /// <summary>A street along x with <paramref name="under"/> below it, or nothing, and a footpath across it with <paramref name="lines"/>.</summary>
        Entity Crossing(BoreLineSet under, BoreLineSet lines)
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet).Clone();
            street.Modules.Clear();
            Build(new float2(-300f, 0f), new float2(300f, 0f), BoreLines.Apply(street, under));
            Build(new float2(0f, -200f), new float2(0f, 200f), BoreLines.Apply(RoadPresets.Get(RoadPresets.Footpath), lines));
            Entity node = RoadNetworkEditor.FindNode(Em, float3.zero, 5f);
            Assert.That(RoadNetworkEditor.IsPathCrossing(Em, node), Is.True);
            return node;
        }

        /// <summary>A street along x with a footpath across it at the origin, <paramref name="reach"/> metres to each side.</summary>
        Entity Crossing(float reach, string path = RoadPresets.Footpath)
        {
            Build(new float2(-300f, 0f), new float2(300f, 0f), RoadPresets.LocalStreet);
            Build(new float2(0f, -reach), new float2(0f, reach), path);
            Entity node = RoadNetworkEditor.FindNode(Em, float3.zero, 5f);
            Assert.That(RoadNetworkEditor.IsPathCrossing(Em, node), Is.True);
            return node;
        }

        int Lifts()
        {
            using EntityQuery lifts = Em.CreateEntityQuery(typeof(StreetLift));
            return lifts.CalculateEntityCount();
        }

        [TestCase(CrossingEnds.Ramps, 0)]
        [TestCase(CrossingEnds.Stairs, 0)]
        [TestCase(CrossingEnds.Lifts, 2)]
        public void ABridgeTakesThePlaceOfTheCrossing(CrossingEnds ends, int lifts)
        {
            Entity node = Crossing(200f);
            CrossingBridgePlan plan = RoadNetworkEditor.PlanCrossingBridge(Em, node, ends, default, TerraformContext.Game);
            Assert.That(plan.Reason, Is.Null);
            long shown = BuildCrossingBridgeCommand.BillCents(Em, plan, TerraformContext.Game), before = m_Budget.BalanceCents;
            double earth = GameSession.TerraformSpent;
            Assert.That(shown, Is.GreaterThan(0));

            var command = new BuildCrossingBridgeCommand(float3.zero, ends, default, TerraformContext.Game);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 1);
            Assert.That(command.Reason, Is.Null);
            Assert.That(command.SegmentsCreated, Is.EqualTo(plan.Roads.Count));
            long owed = (long)math.round((GameSession.TerraformSpent - earth) * 100.0); // the economy charges earthworks at its next step (EconomySystem)
            Assert.That(owed, Is.GreaterThan(0));
            Assert.That(before - m_Budget.BalanceCents + owed, Is.EqualTo(shown).Within(shown / 50), "what was shown is what is paid");
            Assert.That(Lifts(), Is.EqualTo(lifts));
            for (float z = -6f; z <= 6f; z += 0.5f) Assert.That(MapSession.GroundHeight(0f, z), Is.EqualTo(20f).Within(0.1f), $"no bank on the street, {z} m from its middle");
            using (EntityQuery stands = Em.CreateEntityQuery(typeof(StreetLift)))
            using (NativeArray<StreetLift> feet = stands.ToComponentDataArray<StreetLift>(Allocator.Temp))
            {
                foreach (StreetLift lift in feet) Assert.That(MapSession.GroundHeight(lift.Bottom.x, lift.Bottom.z), Is.EqualTo(lift.Bottom.y).Within(0.1f), "its foot is not buried");
            }

            node = RoadNetworkEditor.FindNode(Em, float3.zero, 5f);
            Assert.That(node == Entity.Null || !RoadNetworkEditor.IsPathCrossing(Em, node), Is.True, "nothing crosses on the level");
            using EntityQuery query = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<RoadSegment> roads = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            float top = 0f;
            foreach (RoadSegment road in roads) top = math.max(top, math.max(road.Curve.A.y, road.Curve.D.y));
            Assert.That(top, Is.GreaterThan(24.5f), "over the street with its clearance");
        }

        [Test]
        public void WhatHasNoRoomOrMayNotClimbStairsSaysSo()
        {
            Entity node = Crossing(40f, RoadPresets.CycleTrack);
            Assert.That(RoadNetworkEditor.PlanCrossingBridge(Em, node, CrossingEnds.Ramps, default, TerraformContext.Game).Reason, Is.Not.Null.And.Not.Empty);
            Assert.That(RoadNetworkEditor.PlanCrossingBridge(Em, node, CrossingEnds.Stairs, default, TerraformContext.Game).Reason, Is.Not.Null.And.Not.Empty);
            Assert.That(RoadNetworkEditor.PlanCrossingBridge(Em, Entity.Null, CrossingEnds.Ramps, default, TerraformContext.Game).Reason, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void AFreehandPathGoesOverTheRoadsItIsAskedTo()
        {
            Build(new float2(-300f, 0f), new float2(300f, 0f), RoadPresets.LocalStreet);
            var pieces = new List<Bezier3>();
            for (int z = -200; z < 200; z += 50) pieces.Add(Bezier3.Line(new float3(0f, 0f, z), new float3(0f, 0f, z + 50f)));

            List<FreePathRoad> level = RoadNetworkEditor.PlanFreePath(Em, pieces, RoadPresets.Get(RoadPresets.Footpath), default, false, TerraformContext.Game, out string reason);
            Assert.That(reason, Is.Null);
            Assert.That(level.Exists(p => p.Vertical != RoadVerticalMode.FollowTerrain), Is.False, "a street is met on the level");

            var over = new BuildFreePathCommand(pieces.ToArray(), null, TerraformContext.Game, over: true);
            over.Apply(Em, 1);
            Assert.That(over.PiecesRefused, Is.Zero, over.Reason);
            Assert.That(over.StructureCents, Is.GreaterThan(0));
            for (float z = -6f; z <= 6f; z += 0.5f) Assert.That(MapSession.GroundHeight(0f, z), Is.EqualTo(20f).Within(0.1f), $"no bank on the street, {z} m from its middle");
            Entity node = RoadNetworkEditor.FindNode(Em, float3.zero, 5f);
            Assert.That(node == Entity.Null || !RoadNetworkEditor.IsPathCrossing(Em, node), Is.True);
        }

        [TestCase(CrossingEnds.Ramps)]
        [TestCase(CrossingEnds.Stairs)]
        [TestCase(CrossingEnds.Lifts)]
        public void WhatLiesUnderThePathGoesOverWithIt(CrossingEnds ends)
        {
            BoreLineSet lines = BoreLineSet.None.With(BoreLine.Water).With(BoreLine.Fibre);
            Entity node = Crossing(BoreLineSet.None, lines);
            CrossingBridgePlan plan = RoadNetworkEditor.PlanCrossingBridge(Em, node, ends, default, TerraformContext.Game);
            Assert.That(plan.Reason, Is.Null);
            foreach ((FreePathRoad _, CrossSection section) in plan.Roads) Assert.That(BoreLines.Of(section), Is.EqualTo(lines));

            var command = new BuildCrossingBridgeCommand(float3.zero, ends, default, TerraformContext.Game);
            command.Apply(Em, 1);
            Assert.That(command.Reason, Is.Null);
            using EntityQuery query = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> roads = query.ToEntityArray(Allocator.Temp);
            int paths = 0;
            foreach (Entity road in roads)
            {
                CrossSection section = SegmentCrossSection.Read(Em, road);
                if (section.Class != RoadClass.Footway) continue;
                paths++;
                Assert.That(BoreLines.Of(section), Is.EqualTo(lines), "the main is not cut");
            }

            Assert.That(paths, Is.GreaterThan(2));
        }

        [Test]
        public void LinesThatCannotGoOverKeepTheCrossingAndSayWhy()
        {
            BoreLineSet water = BoreLineSet.None.With(BoreLine.Water);
            Entity node = Crossing(water, water);
            Assert.That(RoadNetworkEditor.PlanCrossingBridge(Em, node, CrossingEnds.Ramps, default, TerraformContext.Game).Reason, Is.Not.Null.And.Not.Empty, "joined under the street");
        }

        [Test]
        public void ACableOfTheStateKeepsTheCrossing()
        {
            UtilityRules.Current = UtilityRules.FromOwners((_, part) => part == "transmission" ? UtilityOwner.State : UtilityOwner.Municipal);
            BoreLineSet grid = BoreLineSet.None.With(BoreLine.Transmission);
            Entity node = Crossing(BoreLineSet.None, grid);
            string states = Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(BoreLines.Apply(RoadPresets.Get(RoadPresets.Footpath), grid));
            Assert.That(states, Is.Not.Null, "the state owns the cable under these rules");
            Assert.That(RoadNetworkEditor.PlanCrossingBridge(Em, node, CrossingEnds.Ramps, default, TerraformContext.Game).Reason, Is.EqualTo(Translations.T(states)));
        }

        [Test]
        public void TheLandItIsCheckedAgainstIsAllItBuildsOn()
        {
            Crossing(200f);
            var command = new BuildCrossingBridgeCommand(float3.zero, CrossingEnds.Ramps, default, TerraformContext.Game);
            float reach = 0f;
            foreach (float2 p in LandPlaces.Of(command, Em)) reach = math.max(reach, math.abs(p.y));
            command.Apply(Em, 1);
            float built = 0f;
            using EntityQuery query = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<RoadSegment> roads = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            foreach (RoadSegment road in roads)
            {
                if (road.Vertical.Elevates()) built = math.max(built, math.max(math.abs(road.Curve.A.z), math.abs(road.Curve.D.z)));
            }

            Assert.That(built, Is.GreaterThan(BuildCrossingBridgeCommand.Radius + 10f), "its ramps reach out");
            Assert.That(reach, Is.GreaterThanOrEqualTo(built - 1f));

            var canal = new BuildCanalBridgeCommand(new[] { new float2(-100f, 0f), new float2(100f, 0f) }, 3, false, false, Core.Roads.Bridges.BridgeForm.Standard, false);
            Assert.That(LandPlaces.Of(canal), Is.EquivalentTo(new[] { new float2(-100f, 0f), new float2(100f, 0f), float2.zero }));
            Assert.That(LandPlaces.Of(new BuildCanalBridgeCommand(null, 3, false, false, Core.Roads.Bridges.BridgeForm.Standard, false)), Is.Null);
            Assert.That(LandPlaces.Of(new SetBridgeLineCommand(new float3(5f, 20f, 7f), BoreLine.Water, true)), Is.EquivalentTo(new[] { new float2(5f, 7f) }));
        }
    }
}
