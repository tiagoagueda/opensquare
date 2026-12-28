using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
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
        }

        [TearDown]
        public void TearDown()
        {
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
            Assert.That(shown, Is.GreaterThan(0));

            var command = new BuildCrossingBridgeCommand(float3.zero, ends, default, TerraformContext.Game);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 1);
            Assert.That(command.Reason, Is.Null);
            Assert.That(command.SegmentsCreated, Is.EqualTo(plan.Roads.Count));
            Assert.That(before - m_Budget.BalanceCents, Is.EqualTo(shown).Within(shown / 50), "what was shown is what is paid");
            Assert.That(Lifts(), Is.EqualTo(lifts));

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
            Entity node = RoadNetworkEditor.FindNode(Em, float3.zero, 5f);
            Assert.That(node == Entity.Null || !RoadNetworkEditor.IsPathCrossing(Em, node), Is.True);
        }
    }
}
