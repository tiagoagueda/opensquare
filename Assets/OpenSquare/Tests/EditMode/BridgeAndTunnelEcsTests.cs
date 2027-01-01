using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// One line over a valley on a bridge and through a hill in a tunnel (#1765): planned with both, billed as it was shown,
    /// given back in full, and the same after a save. Roads, paths and tracks, then a funicular and a monorail.
    /// </summary>
    public class BridgeAndTunnelEcsTests
    {
        sealed class Shape : IHeightSource
        {
            readonly Func<float, float> m_Height;

            public Shape(Func<float, float> height) => m_Height = height;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    heights[(j << HeightTile.Shift) + i] = m_Height(map.Min.x + gi * map.CellSize);
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>Still water at 40 m wherever the ground is below it.</summary>
        sealed class Pools : IWaterSource
        {
            public void FillTile(TerrainMap map, TileKey key, float[] surface)
            {
                HeightTile ground = map.GetBaseTile(key.Level, key.X, key.Z);
                for (int i = 0; i < surface.Length; i++) surface[i] = ground[i & HeightTile.Mask, i >> HeightTile.Shift] < 39.9f ? 40f : float.NaN;
            }

            public void Dispose()
            {
            }
        }

        const ulong Tick = 100;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Bridge And Tunnel Test World");
            BridgeUpkeepSession.Reset();
            TunnelOperationsSession.Reset();
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(7, Start));
        }

        [TearDown]
        public void TearDown()
        {
            BridgeUpkeepSession.Reset();
            TunnelOperationsSession.Reset();
            MapSession.Close();
            RoadEngineering.Reset();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        static void Open(Func<float, float> height, IWaterSource water = null) =>
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 1024f, 4f), new Shape(height), water), "Valley and hill");

        /// <summary>1 between two places, falling to 0 at each over <paramref name="edge"/> metres.</summary>
        static float Between(float x, float from, float to, float edge) => math.saturate(math.min(x - from, to - x) / edge);

        // ------------------------------------------------------------------ roads, paths and tracks

        /// <summary>Ground at 60 m, a valley 40 m deep west of the middle and a hill 50 m high east of it.</summary>
        static float Land(float x) => 60f - 40f * Between(x, -600f, -300f, 40f) + 50f * Between(x, 200f, 520f, 50f);

        static readonly Bezier3 Across = Bezier3.Line(new float3(-900, 0, 0), new float3(900, 0, 0));
        static readonly RoadShape Level = new RoadShape(BridgeStyle.Viaduct);
        static readonly string[] Lines = { "street", "footpath", "metro" };

        static CrossSection Section(string line)
        {
            CrossSection section = RoadPresets.Get(line switch
            {
                "street" => RoadPresets.LocalStreet,
                "footpath" => RoadPresets.Footpath,
                _ => RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current),
            }).Clone();
            section.Modules.Clear();   // what its pipes ask of a bridge or a tunnel is tested with those
            return section;
        }

        BuildRoadCommand Build(CrossSection section)
        {
            var road = new BuildRoadCommand(Across, TerraformContext.Game, section, RoadVerticalMode.ConstantSlopeTunnel, shape: Level);
            road.Apply(Em, Tick);
            Assert.That(road.Reason, Is.Null);
            Assert.That(road.SegmentsCreated, Is.GreaterThan(1), "a piece of its own for the tunnel");
            return road;
        }

        static List<Entity> Segments(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(all.ToArray());
        }

        /// <summary>Metres of a road on bridges and in tunnels, and where each lies, checked against the land.</summary>
        static (float bridged, float tunnelled) Metres(EntityManager em)
        {
            float bridged = 0f, tunnelled = 0f;
            foreach (Entity e in Segments(em))
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                if (em.HasComponent<RoadTunnel>(e))
                {
                    tunnelled += s.Length;
                    Assert.That(math.min(s.Curve.A.x, s.Curve.D.x), Is.GreaterThan(190f), "under the hill");
                    Assert.That(math.max(s.Curve.A.x, s.Curve.D.x), Is.LessThan(530f), "under the hill");
                }

                if (!em.HasBuffer<RoadBridgeSpan>(e)) continue;
                foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(e, true))
                {
                    bridged += (span.T1 - span.T0) * s.Length;
                    float x = s.Curve.Position((span.T0 + span.T1) * 0.5f).x;
                    Assert.That(x, Is.InRange(-610f, -290f), "over the valley");
                }
            }

            return (bridged, tunnelled);
        }

        static long Paid(EntityManager em) => Segments(em).Sum(e => em.GetComponentData<RoadBuilt>(e).PaidCents);

        [TestCaseSource(nameof(Lines))]
        public void ItIsPlannedWithBothAndBilledAsShown(string line)
        {
            Open(Land);
            CrossSection section = Section(line);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, Across, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: Level);
            Assert.That(plan.Valid, Is.True, plan.Issue + " " + plan.Tunnel.Problem);
            Assert.That(plan.TunnelStretches.Count, Is.EqualTo(1));
            Assert.That(plan.Tunnel.Cost, Is.GreaterThan(0.0));
            Assert.That(plan.Structures.Cost, Is.GreaterThan(0.0));
            for (int k = 0; k < plan.Profile.Count; k++) Assert.That(plan.OnStructure[k] && plan.InTunnel[k], Is.False, "never both in one place");

            BuildRoadCommand road = Build(section);
            (float bridged, float tunnelled) = Metres(Em);
            Assert.That(bridged, Is.InRange(200f, 310f));
            Assert.That(tunnelled, Is.InRange(200f, 325f));
            Assert.That(MapSession.GroundHeight(360f, 0f), Is.EqualTo(Land(360f)).Within(0.1f), "the hill stays");
            Assert.That(MapSession.GroundHeight(-450f, 0f), Is.EqualTo(Land(-450f)).Within(0.1f), "the valley is not filled");
            double paid = road.CostCents + road.StructureCents + road.Grading.Cost * 100.0;
            Assert.That(paid, Is.EqualTo(plan.TotalCost * 100.0).Within(1).Percent, "what was shown");
        }

        [TestCaseSource(nameof(Lines))]
        public void AnUndoGivesBothBackInFull(string line)
        {
            Open(Land);
            BuildRoadCommand road = Build(Section(line));
            Assert.That(Paid(Em), Is.EqualTo(road.CostCents + road.StructureCents).Within(2), "its bridge and its tunnel are noted as paid for");
            UndoBuildCommand undo = BuildUndo.EntryFor(road, Start, Tick, 0.0).Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Apply(Em, Tick + 1);
            Assert.That(undo.Undone, Is.EqualTo(road.SegmentsCreated), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(road.CostCents + road.StructureCents).Within(2));
            Assert.That(Segments(Em), Is.Empty);
        }

        [TestCaseSource(nameof(Lines))]
        public void ASaveKeepsBoth(string line)
        {
            Open(Land);
            Build(Section(line));
            var sections = new SaveSection[]
            {
                new RoadSaveSection(), new RoadWorksSaveSection(), new TunnelSaveSection(), new TunnelRunningSaveSection(), new TunnelBoresSaveSection(), new TunnelMouthsSaveSection(),
            };
            using var other = new World("Bridge And Tunnel Loaded World");
            WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
            (float bridged, float tunnelled) was = Metres(Em), now = Metres(other.EntityManager);
            Assert.That(now.bridged, Is.EqualTo(was.bridged).Within(0.01f));
            Assert.That(now.tunnelled, Is.EqualTo(was.tunnelled).Within(0.01f));
            Assert.That(Paid(other.EntityManager), Is.EqualTo(Paid(Em)));
        }

        // ------------------------------------------------------------------ a funicular

        /// <summary>A slope of three in ten with a gully in its lower half and a hump in its upper.</summary>
        static float Slope(float x) => 120f + 0.3f * x - 25f * Between(x, -210f, -90f, 20f) + 40f * Between(x, 60f, 200f, 20f);

        static readonly float3 Foot = new float3(-300, 0, 0), Head = new float3(300, 0, 0);
        static readonly FunicularDig Through = new FunicularDig { Tunnel = true };

        /// <summary>Where a line's bridges and tunnels lie, metres along it.</summary>
        static (float from, float to) Bridged(EntityManager em, Entity line)
        {
            List<LineBridgeSpan> spans = LineBridges.Of(em, line);
            Assert.That(spans, Is.Not.Empty);
            return (spans[0].From, spans[spans.Count - 1].To);
        }

        static (float from, float to) Dug(EntityManager em, Entity line)
        {
            Assert.That(LineTunnels.TunnelsOf(em, line).Count, Is.EqualTo(1));
            DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(line, true);
            return (pieces[0].From, pieces[pieces.Length - 1].To);
        }

        void SameAfterASave(Entity line, params SaveSection[] sections)
        {
            using var other = new World("Line With Both Loaded World");
            WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
            EntityManager em = other.EntityManager;
            Entity loaded = LineTunnels.Lines(em).Single();
            Assert.That(LineBridges.Of(em, loaded), Is.EqualTo(LineBridges.Of(Em, line)));
            Assert.That(Dug(em, loaded), Is.EqualTo(Dug(Em, line)));
            Assert.That(em.GetComponentData<LineBridgeState>(loaded), Is.EqualTo(Em.GetComponentData<LineBridgeState>(line)));
            Assert.That(em.GetComponentData<LineTunnelState>(loaded), Is.EqualTo(Em.GetComponentData<LineTunnelState>(line)));
        }

        /// <summary>Raised ground keeps clear of the bridge of a line over (x, 0), as of a road's.</summary>
        void TheGroundMayNotRiseInto(float x)
        {
            List<OtherLinePart> over = OtherLines.BridgesNear(Em, new float4(x - 1f, -1f, x + 1f, 1f));
            Assert.That(over, Is.Not.Empty);
            float under = float.MaxValue;
            foreach (OtherLinePart p in over) under = math.min(under, p.Low);
            float room = under - MapSession.GroundHeight(x, 0f);
            Assert.That(room, Is.GreaterThan(1.5f));
            GroundStanding standing = Simulation.Utilities.StandingOnGround.Near(Em, new float4(x - 2f, -2f, x + 2f, 2f));
            GroundVerdict Raised(float metres) => standing.Judge(
                MovedGround.Shaped(x - 2f, -2f, x + 2f, 2f, 1f, (px, pz) => math.abs(px - x) < 1.5f && math.abs(pz) < 1.5f ? metres : 0f), (px, pz) => MapSession.GroundHeight(px, pz));
            bool Buries(GroundVerdict v) => v.Things.Any(t => t.Reason == GroundStanding.BuriesBridge);
            Assert.That(Buries(Raised(room - 1f)), Is.False, "room is left");
            Assert.That(Buries(Raised(room + 12f)), Is.True);
        }

        [Test]
        public void AFunicularHasBothPaysForBothAndLosesBoth()
        {
            Open(Slope);
            FunicularType type = Funiculars.Type("funicular.hill");
            Assert.That(FunicularLines.Check(Em, type, Foot, Head, null, Through, default, false, out FunicularProfile p, out _, out _, out _, out LineTunnelPlan tunnels, out LineBridgePlan bridges), Is.Null);
            Assert.That(tunnels.Pieces, Is.Not.Empty);
            Assert.That(bridges.Pieces.Count, Is.EqualTo(1));
            long shown = FunicularLines.CostCents(Em, type, Foot, Head, null, Through, default, inGame: true);
            Assert.That(shown, Is.EqualTo(Funiculars.BuildCostCents(type, p)));
            Assert.That(shown, Is.GreaterThan(bridges.CostCents + tunnels.CostCents + 2 * type.StationCents));

            var place = new PlaceFunicularCommand(type.Id, Foot, Head, null, Through, false);
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.Null);
            Assert.That(place.CostCents, Is.EqualTo(shown));
            Entity line = place.Placed;
            (float from, float to) bridge = Bridged(Em, line), tunnel = Dug(Em, line);
            Assert.That(bridge.from, Is.InRange(80f, 130f), "at the gully");
            Assert.That(bridge.to, Is.InRange(170f, 220f));
            Assert.That(tunnel.from, Is.InRange(350f, 390f), "at the hump");
            Assert.That(tunnel.to, Is.InRange(470f, 510f));
            Assert.That(MapSession.GroundHeight(-150f, 0f), Is.EqualTo(Slope(-150f)).Within(0.1f), "the gully is not filled");
            Assert.That(MapSession.GroundHeight(130f, 0f), Is.EqualTo(Slope(130f)).Within(0.1f), "the hump stays");
            Assert.That(LineTunnels.UnderConstruction(Em, line), Is.True);
            SameAfterASave(line, new FunicularSaveSection(), new LineTunnelSaveSection());
            TheGroundMayNotRiseInto(-150f);

            Assert.That(FunicularLines.Remove(Em, new float3(0f, Slope(0f), 0f), 10f), Is.EqualTo(type.Id));
            Assert.That(Em.Exists(line), Is.False);
            Assert.That(LineTunnels.Lines(Em), Is.Empty);
        }

        // ------------------------------------------------------------------ a monorail

        /// <summary>Ground at 41 m, a river 100 m wide in the west and a hill 60 m high in the east.</summary>
        static float River(float x) => x > -1450f && x < -1350f ? 36f : 41f + 60f * Between(x, -100f, 500f, 60f);

        [Test]
        public void AMonorailHasBothPaysForBothAndLosesBoth()
        {
            Open(River, new Pools());
            MonorailType type = MonorailCatalog.Type(MonorailCatalog.Straddle);
            var points = new[] { new float3(-1900, 0, 0), new float3(-900, 0, 0), new float3(1000, 0, 0) };
            var stations = new[] { true, true, true };
            var depths = new[] { float.NaN, 0f };
            Assert.That(MonorailEditor.Check(Em, type, points, stations, depths, false, out MonorailLayout layout), Is.Null);
            Assert.That(layout.Bridges.Pieces.Count, Is.EqualTo(1));
            Assert.That(layout.Tunnels.Pieces, Is.Not.Empty);

            Entity line = MonorailEditor.AddLine(Em, type.Id, points, stations, depths, 1, false, out string reason, out long cents);
            Assert.That(reason, Is.Null);
            Assert.That(cents, Is.EqualTo(layout.BuildCents(type, 1)).And.GreaterThan(layout.Bridges.CostCents + layout.Tunnels.CostCents));
            (float from, float to) bridge = Bridged(Em, line), tunnel = Dug(Em, line);
            Assert.That(bridge.from, Is.LessThan(500f - 20f), "over the river's channel, 500 m along");
            Assert.That(bridge.to, Is.GreaterThan(500f + 20f).And.LessThan(700f));
            Assert.That(tunnel.from, Is.InRange(1780f, 1880f), "at the hill's foot");
            Assert.That(tunnel.to, Is.InRange(2320f, 2420f));
            foreach (MonorailSupport s in MonorailEditor.Supports(Em, line))
            {
                if (s.Pier) Assert.That(math.abs(s.X + 1400f), Is.GreaterThan(20f), "no pier in the channel");
            }

            SameAfterASave(line, new MonorailSaveSection(), new LineTunnelSaveSection());
            TheGroundMayNotRiseInto(-1400f);
            Assert.That(MonorailEditor.RemoveLine(Em, Em.GetComponentData<MonorailLine>(line).Number), Is.True);
            Assert.That(LineTunnels.Lines(Em), Is.Empty);
        }

        [Test]
        public void AMonorailThatDivesUnderTheRiverHasNoBridge()
        {
            Open(x => River(x - 200f), new Pools());   // room for the ways down at both sides of it
            MonorailType type = MonorailCatalog.Type(MonorailCatalog.Straddle);
            var points = new[] { new float3(-2000, 0, 0), new float3(-400, 0, 0) };
            Assert.That(MonorailEditor.Check(Em, type, points, new[] { true, true }, new[] { 18f }, false, out MonorailLayout layout), Is.Null);
            Assert.That(layout.Bridges, Is.Null);
            Assert.That(layout.Tunnels.Pieces.Exists(p => p.From < 750f && p.To > 850f), Is.True, "under the river from shore to shore");
        }
    }
}
