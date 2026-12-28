using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Canal bridges in the city (#1765): built between two canals over a valley, in the way of roads and lines, saved, drained and broken.</summary>
    public class CanalBridgeLinesTests
    {
        /// <summary>Ground at 21 m, a valley at 2 m between -100 and 100 m, and a canal's bed at 14 m along the x axis beyond 200 m.</summary>
        sealed class Valley : IHeightSource, IWaterSource
        {
            static float2 At(in MapDefinition map, TileKey key, int i, int j)
            {
                int step = 1 << key.Level;
                return map.Min + new float2(math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1), math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1)) * map.CellSize;
            }

            static bool Canal(float2 p) => math.abs(p.x) > 200f && math.abs(p.y) < 30f;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    float2 p = At(map, key, i, j);
                    heights[(j << HeightTile.Shift) + i] = Canal(p) ? 14f : math.abs(p.x) < 100f ? 2f : 21f;
                }
            }

            public void FillTile(TerrainMap map, TileKey key, float[] surface)
            {
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++) surface[(j << HeightTile.Shift) + i] = Canal(At(map.Definition, key, i, j)) ? 20f : float.NaN;
            }

            public void Dispose()
            {
            }
        }

        static readonly float2[] Ends = { new float2(-240f, 0f), new float2(240f, 0f) };
        static readonly SaveSection[] Sections = { new CanalBridgeSaveSection() };

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Canal bridge world");
            var valley = new Valley();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), valley, valley), "Valley");
            CanalBridgeLines.Touch();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            BridgeRules.Current = null;
            DisasterDamage.Reset();
            m_World.Dispose();
        }

        Entity Build(int boat = 3)
        {
            Entity e = CanalBridgeLines.Build(Em, Ends, boat, false, true, BridgeForm.Standard, true, out string reason, out long _);
            Assert.That(reason, Is.Null);
            return e;
        }

        [Test]
        public void ItStandsLevelOverTheValleyOnItsOwnPiersAndFoundations()
        {
            Assert.That(CanalBridgeLines.Check(Em, Ends, 3, false, true, BridgeForm.Standard, true, out CanalBridgePlan plan), Is.Null);
            Assert.That(plan.Days, Is.GreaterThan(0));
            Assert.That(plan.CostCents, Is.GreaterThan(plan.ValueCents), "its cuttings are dug");
            Entity e = Build();
            CanalBridgeShape s = CanalBridgeLines.Shape(Em, e);
            Assert.That(s.Level, Is.EqualTo(20f).Within(0.01f));
            Assert.That(s.Spans.Count, Is.GreaterThan(1));
            Assert.That(s.Supports().Count, Is.GreaterThanOrEqualTo(s.Spans.Count + 1));
            Assert.That(UndergroundIndex.Collect(Em).FindAll(v => BridgeUnderground.IsBuilt(v.Owner)).Count, Is.EqualTo(s.Spans.Count + 1));
            Assert.That(MapSession.GroundHeight(-150f, 0f), Is.LessThanOrEqualTo(20f - s.Section.Depth + 0.05f), "the cutting reaches its bed");
            Assert.That(MapSession.GroundHeight(0f, 0f), Is.EqualTo(2f).Within(0.01f), "the valley is left alone");
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.True);
        }

        [Test]
        public void RoadsAndOtherCanalBridgesKeepClearOfIt()
        {
            Build();
            List<OtherLinePart> parts = OtherLines.Near(Em, new float4(-60f, -60f, 60f, 60f));
            Assert.That(parts, Is.Not.Empty);
            foreach (OtherLinePart p in parts) Assert.That(p.Kind, Is.EqualTo(OtherLineKind.CanalBridge));
            Assert.That(OtherLines.RoadMeets(parts, new float3(0f, 2f, 0f), 5f, 5.5f, false), Is.Null, "a road on the valley's floor");
            Assert.That(OtherLines.RoadMeets(parts, new float3(0f, 13f, 0f), 5f, 5.5f, false), Is.EqualTo(OtherLineKind.CanalBridge));
            Assert.That(CanalBridgeLines.Check(Em, Ends, 1, false, false, BridgeForm.Standard, true, out CanalBridgePlan _), Is.Not.Null, "a second one in the same place");
            var beam = new List<OtherLinePart> { new OtherLinePart { Kind = OtherLineKind.Monorail, A = new float3(3f, 19f, -30f), B = new float3(3f, 19f, 30f), Half = 2f, Over = 4f, Below = 1f } };
            Assert.That(OtherLines.RoadRefusal(Em, beam), Is.EqualTo(OtherLines.LineMeetsCanalBridge));
        }

        [Test]
        public void ItIsNotBuiltThroughARoad()
        {
            var road = Bezier3.Line(new float3(-150f, 21f, -200f), new float3(-150f, 21f, 200f));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, road, null, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Assert.That(CanalBridgeLines.Check(Em, Ends, 3, false, true, BridgeForm.Standard, true, out CanalBridgePlan _), Is.Not.Null);
        }

        [Test]
        public void BrokenOrShutItIsDryAndMendedItHoldsWaterAgain()
        {
            Entity e = Build();
            Assert.That(CanalBridgeLines.SetGates(Em, 1, true), Is.True);
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.False);
            CanalBridgeLines.SetGates(Em, 1, false);
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.True);
            uint before = CanalBridgeLines.Version;
            DisasterDamage.Hit(Em, e, 800, DisasterHazard.Shaking, 1);
            Assert.That(CanalBridgeLines.Broken(Em, e), Is.True);
            Assert.That(CanalBridgeLines.Version, Is.Not.EqualTo(before), "the boats' network and the drawing hear of it");
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.False);
            Assert.That(CanalBridgeLines.Remove(Em, 1), Is.True);
            Assert.That(CanalBridgeLines.All(Em), Is.Empty);
        }

        /// <summary>A slide at one end of a long bridge reaches it, though its middle is far from there; one beside it does not (#1765).</summary>
        [Test]
        public void ABlowAtItsEndReachesItsPiersThere()
        {
            CanalBridgeShape shape = CanalBridgeLines.Shape(Em, Build());
            float3 end = shape.Path.PositionAt(shape.Spans[0].From);
            int Reaches(float x, float z)
            {
                const float r = 20f;
                int At(float px, float pz) => math.abs(px - x) < r && math.abs(pz - z) < r ? 900 : 0;
                return DisasterDamage.Where(Em, At, DisasterHazard.Ground, 1, DamageTargets.All, x - r, z - r, x + r, z + r, e => BridgeDamage.AtSupports(Em, e, At)).Others;
            }

            Assert.That(math.abs(end.x), Is.GreaterThan(60f), "far from its middle");
            Assert.That(Reaches(end.x, end.z + 300f), Is.Zero);
            Assert.That(Reaches(end.x, end.z), Is.EqualTo(1));
        }

        [Test]
        public void ItIsSavedAsItWasBuilt()
        {
            Entity e = Build();
            CanalBridge b = Em.GetComponentData<CanalBridge>(e);
            b.WorksStartMs = GameCalendar.DefaultStartMs;
            b.WorksDays = 40;
            b.Shut = true;
            Em.SetComponentData(e, b);
            var warnings = new List<string>();
            List<SaveChunk> first = WorldSaver.Capture(Em, Sections, warnings);
            WorldSaver.Restore(Em, first, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Entity again = CanalBridgeLines.Find(Em, 1);
            Assert.That(again, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<CanalBridge>(again), Is.EqualTo(b));
            Assert.That(CanalBridgeLines.Shape(Em, again).Spans, Is.Not.Empty);
            List<SaveChunk> second = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(second.Find(c => c.Id == "water.canal-bridges").Data, Is.EqualTo(first.Find(c => c.Id == "water.canal-bridges").Data));
        }
    }
}
