using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Floating bridges on real water (#1765): their hulls go up and down with the tide while the deck and the shore stay, a pontoon needs its depth
    /// at the lowest tide too, and a river in flood digs nothing out from under one.
    /// </summary>
    public class FloatingBridgeTests
    {
        /// <summary>Ground at 44 m with a valley 24 m deep along the z axis: a river 650 m wide with the sea level at 40 m.</summary>
        sealed class River : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    float x = map.Min.x + math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 44f - 24f * math.exp(-x * x / (250f * 250f));
                }
            }

            public void Dispose()
            {
            }
        }

        const float Half = 6f, Rise = 2f, Bed = -30f;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Floating Bridge Test World");
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(7, Start));
            BridgeUpkeepSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            BridgeUpkeepSession.Reset();
            RiverFloodSession.Reset();
            RiverFlowSession.Reset();
            DisasterDamage.Reset();
            MapSession.Close();
            RoadEngineering.Reset();
            BridgeRules.Current = null;
            BridgeUpkeep.Current = null;
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        /// <summary>A sea 30 m deep whose surface is at 0 on average and goes 2 m up and down, or, where it is no sea, a lake 5 m higher that lies still.</summary>
        static void OpenWater(bool sea)
        {
            MapDefinition map = MapDefinition.Create(2048f, 2048f, 8f);
            map.Tide = Tide.WithRange(2f * Rise);
            var open = new TerrainMap(map, new FlatHeightSource(Bed));
            if (!sea) open.PlayWater.Add(WaterBodyKind.Basin, 128, 128, 0, 0, map.SamplesX - 1, map.SamplesZ - 1, fullLevel: 5f, level: 5f);
            MapSession.Open(open, sea ? "Sea" : "Lake");
        }

        static BridgePath Straight(float height, float length)
        {
            var points = new float3[33];
            for (int k = 0; k < points.Length; k++) points[k] = new float3(0f, height, length * k / (points.Length - 1));
            return new BridgePath(points);
        }

        static BridgeSpan[] Floating(float length)
        {
            var spans = new BridgeSpan[3];
            for (int i = 0; i < spans.Length; i++) spans[i] = new BridgeSpan(i * length, (i + 1) * length, BridgeType.Viaduct, form: BridgeForm.Floating);
            return spans;
        }

        /// <summary>The lowest and the highest point of all but the cables.</summary>
        static (float Low, float High) Reach(RoadMeshBuilder mesh)
        {
            float low = float.MaxValue, high = float.MinValue;
            for (int subMesh = 0; subMesh < RoadMeshBuilder.CableSubMesh; subMesh++)
            {
                foreach (int i in mesh.TrianglesOf(subMesh))
                {
                    low = math.min(low, mesh.Vertices[i].y);
                    high = math.max(high, mesh.Vertices[i].y);
                }
            }

            return (low, high);
        }

        [Test]
        public void ItsHullsAreApartFromTheDeckOnTheSeaAndTheColumnsReachThemAtEveryTide()
        {
            const float height = 12f, length = 60f;
            OpenWater(sea: true);
            var mesh = new RoadMeshBuilder { DeckEdgeDepth = RoadMeshBuilder.SlabDepth, OnTide = new RoadMeshBuilder() };
            BridgeSpan[] spans = Floating(length);
            mesh.AddBridges(Straight(height, 3f * length), spans, Half);
            var size = new BridgePontoon(2f * Half, length);
            float under = height - BridgeRules.Current.DepthAt(BridgeType.Viaduct, length, BridgeForm.Floating);
            (float low, float high) = Reach(mesh.OnTide);
            Assert.That(low, Is.EqualTo(-size.Draught).Within(0.01f), "drawn at mean water");
            Assert.That(high, Is.EqualTo(size.TopAt(0f, under, Rise)).Within(0.01f));
            Assert.That(high + Rise, Is.LessThan(under), "it does not touch the deck at high water");
            Assert.That(Reach(mesh).Low, Is.LessThan(high - Rise).And.GreaterThan(Bed + 1f), "columns down to the hull at low water, and no pier to the bed");
            float line = float.MaxValue;
            foreach (int i in mesh.OnTide.TrianglesOf(RoadMeshBuilder.CableSubMesh)) line = math.min(line, mesh.OnTide.Vertices[i].y);
            Assert.That(line + Rise, Is.LessThanOrEqualTo(Bed + 0.1f), "its lines are held in the bed at high water too");

            mesh.Clear();
            Assert.That(mesh.OnTide.Vertices, Is.Empty, "cleared with the rest");
        }

        [Test]
        public void OnWaterWithoutATideItsHullsAreDrawnWithTheRest()
        {
            OpenWater(sea: false);
            var mesh = new RoadMeshBuilder { DeckEdgeDepth = RoadMeshBuilder.SlabDepth, OnTide = new RoadMeshBuilder() };
            mesh.AddBridges(Straight(17f, 180f), Floating(60f), Half);
            Assert.That(mesh.OnTide.Vertices, Is.Empty);
            Assert.That(Reach(mesh).Low, Is.EqualTo(5f - new BridgePontoon(2f * Half, 60f).Draught).Within(0.01f));
        }

        [Test]
        public void TheFloatingHalvesOfADrawSpanHaveTheirHullsOnTheTideAndItsLiftingEndsNone()
        {
            OpenWater(sea: true);
            BridgeFormSpec spec = null;
            foreach (BridgeFormSpec form in BridgeRules.Current.Forms) if (form.Form == BridgeForm.FloatingDraw) spec = form;
            float length = spec.MainSpan;
            var span = new BridgeSpan(0f, length, spec.Family, form: spec.Form);
            BridgePath path = Straight(12f, length);
            Bezier3 curve = Bezier3.Line(new float3(0f, 12f, 0f), new float3(0f, 12f, length));
            var pieces = new List<(float From, float To)>();
            MovableMotion.Pieces(new MovableFrame(spec.Form, length, RoadPresets.Get(RoadPresets.LocalStreet).HalfWidth, spec.DepthAt(length)), pieces);
            Assert.That(pieces.Count, Is.EqualTo(4));
            for (int i = 0; i < pieces.Count; i++)
            {
                (float from, float to) = pieces[i];
                var piece = new RoadMeshBuilder { OnTide = new RoadMeshBuilder() };
                piece.AddMovablePiece(path, curve.Sub(from / length, to / length), RoadPresets.Get(RoadPresets.LocalStreet), span, i, from, to);
                Assert.That(piece.Vertices, Is.Not.Empty);
                Assert.That(piece.OnTide.Vertices.Count > 0, Is.EqualTo(i == 1 || i == 2), $"piece {i}");
            }
        }

        [Test]
        public void ItsDepthIsCountedAtTheLowestTideByTheMapAndByTheDesigner()
        {
            OpenWater(sea: true);
            TerrainMap map = MapSession.Current;
            Assert.That(map.WaterDepthAt(float2.zero), Is.EqualTo(-Bed).Within(0.01f));
            Assert.That(map.LowWaterDepthAt(float2.zero), Is.EqualTo(-Bed - Rise).Within(0.01f));
            foreach (BridgeStation s in Straight(12f, 60f).Stations(map))
            {
                Assert.That(s.Water, Is.EqualTo(Rise).Within(0.01f), "the height over it counts at the highest");
                Assert.That(s.LowWaterDepth, Is.EqualTo(map.LowWaterDepthAt(float2.zero)).Within(0.01f));
            }

            OpenWater(sea: false);
            Assert.That(MapSession.Current.LowWaterDepthAt(float2.zero), Is.EqualTo(5f - Bed).Within(0.01f));
        }

        [TestCase(BridgeForm.Standard, true)]
        [TestCase(BridgeForm.Floating, false)]
        public void ARiverInFloodWashesTheGroundFromUnderPiersAndNotFromUnderPontoons(BridgeForm form, bool digs)
        {
            MapDefinition definition = MapDefinition.Create(2048f, 2048f, 8f);
            definition.SeaLevel = 40f;
            var points = new float2[21];
            for (int i = 0; i < points.Length; i++) points[i] = new float2(0f, -1000f + 100f * i);
            MapSession.Open(new TerrainMap(definition, new River()) { WaterLines = new[] { new WaterLine { Kind = "river", Points = points, Width = 600f } } }, "River");
            var shape = new RoadShape(BridgeStyle.Viaduct, 14f, 14f) { BridgeForm = form };
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-450f, 0f, 0f), new float3(450f, 0f, 0f)), null, RoadVerticalMode.ConstantSlopeElevated,
                TerraformContext.ScenarioEditor, out _, out _, shape: shape), Is.EqualTo(1));
            Entity road;
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment)))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp)) road = all[0];
            Assert.That(Em.GetBuffer<RoadBridgeSpan>(road)[0].Form, Is.EqualTo(form));
            BridgeUpkeepSystem.Step(Em, Start, 0, null, BridgeUpkeep.Current);

            // The river far over its banks.
            RiverFlow flow = RiverFlowSession.Current;
            Assert.That(flow, Is.Not.Null);
            var weather = new RiverWeather();
            weather.Add(0.001, 0, 10);
            flow.Step(weather, 1000, null, 2027);
            foreach (RiverReach reach in flow.Reaches) reach.FlowM3s = reach.InflowM3s = 20_000;
            RiverFloodSession.Step(Em, Start);
            Assert.That(RiverFloodSession.Active, Is.True);

            BridgeOperations.FloodDay(Em, BridgeOperations.Bridges(Em), 7, Start, BridgeUpkeep.Current);
            Assert.That(BridgeUpkeepSession.TryGet(road, out BridgeCell cell), Is.True);
            Assert.That(cell.Scour, digs ? Is.GreaterThan(0f) : Is.Zero);
        }
    }
}
