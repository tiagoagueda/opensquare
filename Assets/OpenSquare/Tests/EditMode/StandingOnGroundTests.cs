using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Earthworks in a city (issue #1808, <see cref="StandingOnGround"/>): the
    /// brush, the slope tool, walls and canals are refused with the reason under
    /// a building and over a metro, and take a road and its poles along.
    /// </summary>
    public class StandingOnGroundTests
    {
        const float Ground = 10f;
        const string Source = "test metro";
        World m_World;
        TerrainMap m_Map;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(Ground));
            MapSession.Open(m_Map, "Standing on ground");
            m_World = new World("Standing on ground test");
            m_World.CreateSystem<SimClockSystem>();
            EconomySession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            UndergroundIndex.Unregister(Source);
            EconomySession.Reset();
            m_World.Dispose();
            RoadEngineering.Reset();
            MapSession.Close();
        }

        void House(float x, float z)
        {
            Entity e = Em.CreateEntity(typeof(Building));
            PersistentIds.Assign(Em, e);
            var lot = new Rect2(new float2(x, z), new float2(0f, -1f), new float2(6f, 6f));
            Em.SetComponentData(e, new Building { Plot = lot, Footprint = lot, GroundLevel = Ground, Floors = 2 });
        }

        /// <summary>A tube along z = 0 whose roof lies <paramref name="depthM"/> under the ground.</summary>
        static void Metro(float depthM) => UndergroundIndex.Register(Source, (em, into) => into.Add(new UndergroundVolume(
            new UndergroundOwner(UndergroundKind.Tunnel, 1), new Vector3(-500f, Ground - depthM - 3f, 0f), new Vector3(500f, Ground - depthM - 3f, 0f), 3f, 3f)));

        Entity Road()
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150f, Ground, 0f), new float3(150f, Ground, 0f)));
            return RoadNetworkEditor.FindSegment(Em, new float3(0f, Ground, 0f), 5f, out _);
        }

        TerraformCommand Brush(float x, float z, float metres, float radius = 64f, TerraformContext context = TerraformContext.ScenarioEditor)
        {
            var c = new TerraformCommand(new TerraformBrush
            {
                Centre = new float2(x, z), Radius = radius, Strength = math.abs(metres), Operation = metres < 0f ? TerraformOperation.Lower : TerraformOperation.Raise,
            }, context);
            c.Apply(Em, 1);
            return c;
        }

        float At(float x, float z) => m_Map.HeightAt(new float2(x, z));

        static float2[] Line(float x0, float z0, float x1, float z1) => new[] { new float2(x0, z0), new float2(x1, z1) };

        [Test]
        public void TheBrushShapesTheGroundAroundAHouse()
        {
            House(0f, 0f);
            for (int k = 0; k < 20; k++) Assert.That(Brush(40f, 0f, -2f).Reason, Is.Null);
            Assert.That(At(40f, 0f), Is.EqualTo(Ground - (34f - SparedGround.ReachOf(8f)) * SparedGround.Slope).Within(0.1f), "dug as deep as a slope from the plot's edge allows, not the forty metres");
            for (float x = -6f; x <= 6f; x += 1.5f)
            for (float z = -6f; z <= 6f; z += 1.5f) Assert.That(At(x, z), Is.EqualTo(Ground), $"the plot keeps its ground at {x}, {z}");
            for (float x = 6f; x < 40f; x += 1f) Assert.That(At(x, 0f) - At(x + 1f, 0f), Is.LessThanOrEqualTo(SparedGround.Slope + 1e-2f), $"no sheer edge at {x}");
        }

        [Test]
        public void WhatIsPricedAroundAHouseIsWhatIsMoved()
        {
            House(0f, 0f);
            foreach (int spacing in new[] { 0, TerrainDetail.TwoMetres })
            {
                var brush = new TerraformBrush { Centre = new float2(20f, 4f), Radius = 30f, Strength = 1f, Operation = TerraformOperation.Raise, DetailSpacing = spacing };
                StandingOnGround.Asked asked = StandingOnGround.Brush(Em, m_Map, brush);
                Assert.That(asked.Around, Is.True);
                TerraformResult whole = Terraformer.Estimate(m_Map, brush, TerraformContext.Game), quote = Terraformer.Estimate(m_Map, brush, TerraformContext.Game, asked.Spared);
                Assert.That(quote.Volume, Is.GreaterThan(0.0).And.LessThan(whole.Volume));
                float[] before = Heights(20f, -26f);
                var c = new TerraformCommand(brush, TerraformContext.Game);
                c.Apply(Em, 1);
                Assert.That(c.Reason, Is.Null);
                Assert.That(c.Result.Volume, Is.EqualTo(quote.Volume));
                Assert.That(c.Result.Cost, Is.EqualTo(quote.Cost));
                float[] after = Heights(20f, -26f);
                for (int k = 0; k < before.Length; k++) Assert.That(asked.Moved.At(20f, -26f + 2.5f * k), Is.EqualTo(after[k] - before[k]).Within(0.05f), $"at {spacing}, point {k}");
            }
        }

        [Test]
        public void RestoringBesideAHousePutsItsPlotBackNowhere()
        {
            Brush(0f, 0f, 3f, 60f);
            Terraformer.Apply(m_Map, new TerraformBrush { Centre = new float2(10f, 0f), Radius = 20f, Strength = 1f, Operation = TerraformOperation.Raise, DetailSpacing = TerrainDetail.TwoMetres }, TerraformContext.ScenarioEditor);
            House(0f, 0f);
            float corner = At(6f, 6f), middle = At(0f, 0f);
            var brush = new TerraformBrush { Centre = new float2(10f, 0f), Radius = 60f, Strength = 0.35f, Operation = TerraformOperation.Restore };
            for (int k = 0; k < 10; k++)
            {
                var c = new TerraformCommand(brush, TerraformContext.ScenarioEditor);
                c.Apply(Em, 1);
                Assert.That(c.Reason, Is.Null.Or.EqualTo(GroundStanding.NoSteeper));
            }

            Assert.That(At(6f, 6f), Is.EqualTo(corner).Within(1e-4f));
            Assert.That(At(0f, 0f), Is.EqualTo(middle).Within(1e-4f));
            Assert.That(At(34f, 0f), Is.LessThan(Ground + 1f), "the rest goes back");
        }

        /// <summary>An overhead line of 160 m at 15 kV: two end poles, and one between them.</summary>
        double Poles() => Poles(new float3(-80f, Ground, 212f), new float3(80f, Ground, 212f));

        double Poles(float3 a, float3 b)
        {
            LineType type = UtilityCatalog.Line("power.mv_overhead");
            Entity Point(float3 at)
            {
                Entity e = Em.CreateEntity(typeof(UtilityPoint));
                PersistentIds.Assign(Em, e);
                Em.SetComponentData(e, new UtilityPoint { Position = at, Kind = UtilityKind.Power, Rating = type.Rating });
                return e;
            }

            Entity line = Em.CreateEntity(typeof(UtilityLine));
            PersistentIds.Assign(Em, line);
            Em.SetComponentData(line, new UtilityLine { A = Point(a), B = Point(b), Type = type.Id, Length = 160f });
            return GroundRelay.SupportCents(type);
        }

        [Test]
        public void AStrokePaysForEachMetreOfRoadOnceHoweverLongItIsHeldAndFastTheGameRuns()
        {
            Entity road = Road();
            double full = GroundRelay.CentsPerMetre(SegmentCrossSection.Read(Em, road)) * 300.0 / 100.0;
            Assert.That(full, Is.GreaterThan(0.0));
            double relay = 0.0, first = 0.0;
            for (int k = 0; k < 6; k++)
            {
                // Even over the whole road, half way to a full relaying at each step.
                var c = new TerraformCommand(new TerraformBrush { Centre = float2.zero, Radius = 400f, Strength = 0.25f, Operation = TerraformOperation.Raise }, TerraformContext.Game, stroke: 5);
                StandingOnGround.Asked asked = StandingOnGround.Brush(Em, m_Map, c.Brush);
                long before = asked.RelayCents(Em, RelayStrokes.Of(Em, c.Issuer, 5, (ulong)(10 + 96 * k)));
                c.Apply(Em, (ulong)(10 + 96 * k)); // 16x, five steps a second
                Assert.That(c.Reason, Is.Null);
                Assert.That(c.Result.Relay, Is.EqualTo(before / 100.0), "shown before, and charged");
                Assert.That(c.Result.Cost, Is.EqualTo(c.Result.Volume * Terraformer.GameCostPerCubicMetre + c.Result.Relay).Within(0.01));
                relay += c.Result.Relay;
                if (k == 0) first = relay;
            }

            Assert.That(first, Is.EqualTo(full / 2.0).Within(full * 0.01));
            Assert.That(relay, Is.EqualTo(full).Within(full * 0.01), "once, not three times");

            var other = new TerraformCommand(new TerraformBrush { Centre = float2.zero, Radius = 400f, Strength = 0.25f, Operation = TerraformOperation.Lower }, TerraformContext.Game, stroke: RelayStrokes.Next(Em, Core.Politics.GovernanceActors.LocalPlayer, 0));
            Assert.That(other.Stroke, Is.EqualTo(6));
            other.Apply(Em, 490);
            Assert.That(other.Result.Relay, Is.EqualTo(full / 2.0).Within(full * 0.01), "a new stroke is new work, in the same tick too, as in a paused shared game");
            for (int k = 0; k < 2; k++)
            {
                var alone = new TerraformCommand(k == 0 ? new TerraformBrush { Centre = float2.zero, Radius = 400f, Strength = 0.25f, Operation = TerraformOperation.Raise } : other.Brush, TerraformContext.Game);
                alone.Apply(Em, 490);
                Assert.That(alone.Result.Relay, Is.EqualTo(full / 2.0).Within(full * 0.01), "a step without a number pays for itself");
            }

            var editor = new TerraformCommand(other.Brush, TerraformContext.ScenarioEditor);
            editor.Apply(Em, 600);
            Assert.That(editor.Result.Cost, Is.Zero);
        }

        [Test]
        public void PolesArePaidOneByOne()
        {
            double pole = Poles();
            var c = new TerraformCommand(new TerraformBrush { Centre = new float2(0f, 212f), Radius = 400f, Strength = 1f, Operation = TerraformOperation.Raise }, TerraformContext.Game);
            c.Apply(Em, 1);
            Assert.That(c.Result.Relay, Is.EqualTo(3.0 * pole / 100.0).Within(0.05));
        }

        [Test]
        public void AStrokeUnderWayIsSavedAndAnEndedOneIsNot()
        {
            var work = new RelayWork();
            work.Move(7, 2, 5, 0.2f, 100.0);
            RelayStrokes.Keep(Em, 3, 8, 0, work);
            var section = new RelayStrokesSaveSection();
            var bytes = new System.IO.MemoryStream();
            var warnings = new System.Collections.Generic.List<string>();
            section.Write(new SaveWriter(Em, bytes, warnings));
            RelayStrokes.Keep(Em, 3, 9, 1, new RelayWork());
            bytes.Position = 0;
            section.Read(new SaveReader(Em, bytes, section.Version, new System.Collections.Generic.Dictionary<ulong, Entity>(), warnings));
            Assert.That(bytes.Position, Is.EqualTo(bytes.Length));
            Assert.That(RelayStrokes.Of(Em, 3, 8, 1).PartsOf(7, 1), Is.EqualTo(5));
            Assert.That(RelayStrokes.Of(Em, 3, 8, 1).Move(7, 2, 5, 1f, 100.0), Is.EqualTo(60.0).Within(1e-3), "what is left of it");
            Assert.That(RelayStrokes.Of(Em, 4, 8, 1).Move(7, 2, 5, 1f, 100.0), Is.EqualTo(100.0).Within(1e-3), "another player's own");
            Assert.That(RelayStrokes.Of(Em, 3, 9, 1).PartsOf(7, 1), Is.EqualTo(1), "their next stroke");
            Assert.That(RelayStrokes.Of(Em, 3, 8, 1 + StrokeCount.LongestTicks).PartsOf(7, 1), Is.EqualTo(1), "over");
            Assert.That(RelayStrokes.All(Em)[0].stroke.Count.Steps, Is.EqualTo(1));
            Assert.That(StrokeCount.FastestSpeed, Is.EqualTo(GameSpeed.Fastest));

            // Version 1 had no number: its strokes are over.
            var older = new System.IO.MemoryStream();
            var o = new System.IO.BinaryWriter(older);
            o.Write(1);
            o.Write(3);
            o.Write(0UL);
            o.Write(1);
            o.Write(7UL);
            o.Write(2);
            o.Write(5);
            o.Write(0.2f);
            older.Position = 0;
            section.Read(new SaveReader(Em, older, 1, new System.Collections.Generic.Dictionary<ulong, Entity>(), warnings));
            Assert.That(older.Position, Is.EqualTo(older.Length));
            Assert.That(RelayStrokes.All(Em), Is.Empty);
            RelayStrokes.Keep(Em, 3, 8, 0, work);

            using (EntityQuery q = Em.CreateEntityQuery(typeof(SimClock)))
            {
                SimClock clock = q.GetSingleton<SimClock>();
                clock.Tick = 1 + StrokeCount.LongestTicks;
                q.SetSingleton(clock);
            }

            var none = new System.IO.MemoryStream();
            section.Write(new SaveWriter(Em, none, warnings));
            Assert.That(none.Length, Is.Zero, "a save without a stroke has no such section");
        }

        [Test]
        public void TakingATerraceAwayPaysForItsRoadAndTheUndoGivesItBack()
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            BuildWallCommand wall = Wall(WallKind.Retaining, Line(0f, -200f, 0f, 200f), Ground + 3f);
            Assert.That(wall.Reason, Is.Null);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-10f, Ground + 3f, -40f), new float3(-10f, Ground + 3f, 40f)));
            Entity road = RoadNetworkEditor.FindSegment(Em, new float3(-10f, Ground + 3f, 0f), 5f, out _);
            double full = GroundRelay.CentsPerMetre(SegmentCrossSection.Read(Em, road)) * 80.0;
            budget.Receive("grants:test", 1_000_000_00);
            long start = budget.BalanceCents;

            var remove = new RemoveWallCommand(wall.Built);
            remove.Apply(Em, 2);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(remove.CostCents, Is.EqualTo(full).Within(full * 0.02), "three metres down: relaid entirely");
            Assert.That(budget.BalanceCents, Is.EqualTo(start - remove.CostCents));

            var undo = new BuildWallCommand(WallKind.Retaining, Line(0f, -200f, 0f, 200f), Ground + 3f, float.NaN, null, true, float.NaN, false)
            {
                Free = true, Before = StoodBefore.Read(remove.Stood),
            };
            undo.Apply(Em, 3);
            Assert.That(undo.Reason, Is.Null);
            Assert.That(undo.CostCents, Is.Zero);
            Assert.That(undo.RefundCents, Is.EqualTo(remove.CostCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(start));

            var older = new byte[16];
            System.Array.Copy(remove.Stood, older, 16);
            Assert.That(StoodBefore.Read(older).WorkId, Is.EqualTo(wall.Built), "an undo kept by an older game");
            Assert.That(StoodBefore.Read(older).PaidCents, Is.Zero);
        }

        [Test]
        public void TheBulldozesBillLeavesOutThePolesItTakesFirst()
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            budget.Receive("grants:test", 1_000_000_00);
            BuildWallCommand wall = Wall(WallKind.Retaining, Line(0f, -200f, 0f, 200f), Ground + 3f);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-10f, Ground + 3f, -40f), new float3(-10f, Ground + 3f, 40f)));
            float3 a = new float3(-6f, Ground + 3f, -80f), b = new float3(-6f, Ground + 3f, 80f);
            double pole = Poles(a, b);
            var line = new AreaBulldoze.Item(DemolitionFilter.Utilities, new RemoveUtilityCommand(math.lerp(a, b, 0.35f), 0.1f), Bezier3.Line(a, b), 1f);
            var works = new AreaBulldoze.Item(DemolitionFilter.Utilities, new RemoveWallCommand(wall.Built), Bezier3.Line(a, b), 1f);

            AreaBill alone = AreaBulldozeBill.Of(Em, new[] { works }), both = AreaBulldozeBill.Of(Em, new[] { line, works });
            Assert.That(both.RelayCents, Is.GreaterThan(0), "the road stays, and is relaid");
            Assert.That(alone.RelayCents - both.RelayCents, Is.EqualTo(3.0 * pole).Within(3.0), "the line goes first, with its three poles");

            var first = new RemoveUtilityCommand(math.lerp(a, b, 0.35f), 0.1f);
            first.Apply(Em, 2);
            Assert.That(first.Removed, Is.Not.Null, first.Reason);
            long before = budget.BalanceCents;
            var remove = new RemoveWallCommand(wall.Built);
            remove.Apply(Em, 2);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(remove.CostCents, Is.EqualTo(both.RelayCents), "shown is paid");
            Assert.That(before - budget.BalanceCents, Is.EqualTo(both.RelayCents));
        }

        [Test]
        public void NothingDigsUnderAHouse()
        {
            House(0f, 0f);
            TerraformCommand brush = Brush(0f, 0f, -2f, 8f);
            Assert.That(brush.Reason, Is.Not.Null, "all of it lies on the plot, or as near as nothing may move");
            Assert.That(brush.Result.Applied, Is.False);
            Assert.That(At(0f, 0f), Is.EqualTo(Ground));
            Assert.That(Brush(200f, 0f, -2f).Reason, Is.Null);

            var slope = new TerraformSlopeCommand(new float2(-100f, 0f), new float2(210f, 0f), 16f, TerraformContext.ScenarioEditor);
            slope.Apply(Em, 1);
            Assert.That(slope.Reason, Is.EqualTo(brush.Reason));

            var canal = new DigCanalCommand(Line(0f, -100f, 0f, 100f), new[] { 10f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage, true);
            canal.Apply(Em, 1);
            Assert.That(canal.Built, Is.EqualTo(0));
            Assert.That(canal.Reason, Is.EqualTo(brush.Reason));

            var wall = new BuildWallCommand(WallKind.FloodWall, Line(0f, -100f, 0f, 100f), Ground + 2f, float.NaN, null, true, float.NaN, true);
            wall.Apply(Em, 1);
            Assert.That(wall.Built, Is.EqualTo(0));
            Assert.That(wall.Reason, Is.EqualTo(brush.Reason));
        }

        [Test]
        public void AMetroKeepsItsCoverInTheEditorToo()
        {
            Metro(depthM: 5f);
            Assert.That(Brush(0f, 0f, -2f).Reason, Is.Null, "3 m left");
            Assert.That(Brush(0f, 0f, -2f).Reason, Is.Not.Null, "1 m would be");
            Assert.That(At(0f, 0f), Is.EqualTo(Ground - 2f).Within(1e-3f));
            Assert.That(Brush(0f, 0f, 2f).Reason, Is.Null, "filling it again");

            var canal = new DigCanalCommand(Line(200f, -100f, 200f, 100f), new[] { 10f }, new[] { 6f }, CanalBank.Earth, CanalUse.Drainage, true);
            canal.Apply(Em, 1);
            Assert.That(canal.Built, Is.EqualTo(0));
            Assert.That(canal.Reason, Is.Not.Null);
        }

        [Test]
        public void ACellarStopsADigBesideItsHouse()
        {
            UndergroundIndex.Register(Source, (em, into) => into.Add(
                UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, 1), 0f, 0f, System.Numerics.Vector2.UnitY, 20f, 20f, Ground - 0.5f, Ground - 4f)));
            Assert.That(Brush(0f, 0f, -0.2f).Reason, Is.Not.Null);
        }

        [Test]
        public void ARoadRisesWithItsGroundUpToItsSteepestSlope()
        {
            Entity road = Road();
            RoadSegment before = Em.GetComponentData<RoadSegment>(road);
            Entity pole = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, pole);
            Em.SetComponentData(pole, new UtilityPoint { Position = new float3(-150f, Ground, 12f), Kind = UtilityKind.Power, Rating = 100 });

            Assert.That(Brush(-150f, 0f, 1f, 200f).Reason, Is.Null);
            RoadSegment after = Em.GetComponentData<RoadSegment>(road);
            Assert.That(after.Curve.A.y, Is.EqualTo(before.Curve.A.y + 1f).Within(0.02f), "its end went up with the ground");
            Assert.That(Em.GetComponentData<RoadNode>(after.Start).Position.y, Is.EqualTo(after.Curve.A.y).Within(1e-3f));
            Assert.That(Em.GetComponentData<UtilityPoint>(pole).Position.y, Is.EqualTo(Ground + 1f).Within(0.02f));

            TerraformCommand steep = Brush(0f, 0f, -10f, 32f);
            Assert.That(steep.Reason, Is.EqualTo(GroundStanding.TooSteep));
        }

        [Test]
        public void ACanalAcrossARoadAsksForABridge()
        {
            Road();
            var canal = new DigCanalCommand(Line(0f, -100f, 0f, 100f), new[] { 10f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage, true);
            canal.Apply(Em, 1);
            Assert.That(canal.Built, Is.EqualTo(0));
            Assert.That(canal.Reason, Is.EqualTo(GroundStanding.BridgeFirst));

            var wall = new BuildWallCommand(WallKind.FloodWall, Line(40f, -100f, 40f, 100f), Ground + 2f, float.NaN, null, true, float.NaN, true);
            wall.Apply(Em, 1);
            Assert.That(wall.Reason, Is.Null, "a flood wall crosses it, with a gate");
        }

        BuildWallCommand Wall(WallKind kind, float2[] line, float top, bool highSideLeft = true)
        {
            var c = new BuildWallCommand(kind, line, top, float.NaN, null, highSideLeft, float.NaN, true);
            c.Apply(Em, 1);
            return c;
        }

        DigCanalCommand Dig(float2[] line, StoodBefore before = null)
        {
            var c = new DigCanalCommand(line, new[] { 10f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage, true) { Before = before };
            c.Apply(Em, 1);
            return c;
        }

        [Test]
        public void ALeveeDoesNotBuryAStreetNorAHouseAtItsFoot()
        {
            Road();
            BuildWallCommand levee = Wall(WallKind.Levee, Line(0f, -100f, 0f, 100f), Ground + 3f);
            Assert.That(levee.Reason, Is.Not.Null);
            Assert.That(levee.Built, Is.EqualTo(0));
            Assert.That(At(0f, 0f), Is.EqualTo(Ground).Within(0.05f));

            House(410f, 0f); // 4 m past the crest's edge: under its slope
            Assert.That(Wall(WallKind.Levee, Line(400f, -100f, 400f, 100f), Ground + 3f).Reason, Is.Not.Null);
            Assert.That(Wall(WallKind.Levee, Line(300f, -100f, 300f, 100f), Ground + 3f).Reason, Is.Null, "where nothing stands");
        }

        [Test]
        public void ATerracesWallStaysWhileAHouseStandsOnIt()
        {
            BuildWallCommand wall = Wall(WallKind.Retaining, Line(0f, -60f, 0f, 60f), Ground + 3f);
            Assert.That(wall.Reason, Is.Null);
            Assert.That(At(-10f, 0f), Is.EqualTo(Ground + 3f).Within(0.05f), "the terrace");
            Entity pole = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, pole);
            Em.SetComponentData(pole, new UtilityPoint { Position = new float3(-10f, Ground + 3f, 30f), Kind = UtilityKind.Power, Rating = 100 });
            House(-10f, 0f);

            var remove = new RemoveWallCommand(wall.Built);
            remove.Apply(Em, 2);
            Assert.That(remove.Removed, Is.False);
            Assert.That(remove.Reason, Is.EqualTo(Brush(-10f, 0f, -1f, 8f).Reason));
            Assert.That(At(-10f, 0f), Is.EqualTo(Ground + 3f).Within(0.05f));

            using (EntityQuery houses = Em.CreateEntityQuery(typeof(Building))) Em.DestroyEntity(houses);
            remove = new RemoveWallCommand(wall.Built);
            remove.Apply(Em, 3);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(At(-10f, 0f), Is.EqualTo(Ground).Within(0.05f));
            Assert.That(Em.GetComponentData<UtilityPoint>(pole).Position.y, Is.EqualTo(Ground).Within(0.05f), "its pole goes down with it");
        }

        [Test]
        public void AQuayAtACanalsEdgeCanBeTakenAwayAndLeavesTheCanalAsItWas()
        {
            Waterworks works = WaterworksSession.Current;
            var ground = WaterworksSession.Ground(m_Map);
            CanalPlan channel = Waterworks.PlanCanal(ground, null, new[] { 0f, 0f }, new[] { -300f, 300f }, new[] { 40f }, new[] { 3f }, CanalBank.Earth, CanalUse.Navigation);
            Assert.That(channel.Reason, Is.Null);
            WaterCanal canal = works.BuildCanal(channel, ground, 0, false);
            float level = canal.Pounds[0].Level;
            float[] Bed()
            {
                var bed = new float[13 * 41];
                for (int k = 0; k < bed.Length; k++) bed[k] = At(-24f + 4f * (k % 13), -100f + 5f * (k / 13));
                return bed;
            }

            float[] before = Bed();
            WallPlan plan = Waterworks.PlanWall(ground, null, WallKind.Quay, null, new[] { 20f, 20f }, new[] { -80f, 80f }, float.NaN, 5f,
                waterAt: (i, j) => math.abs(ground.MinX + i * 8f) <= 20f && math.abs(ground.MinZ + j * 8f) <= 300f ? level : float.NaN);
            Assert.That(plan.Reason, Is.Null);
            Assert.That(StandingOnGround.Wall(Em, m_Map, plan).Verdict.Reason, Is.Null, "a quay is built at a canal's edge");
            WaterWall quay = works.BuildWall(plan, ground, 0, false);
            Assert.That(Bed(), Is.Not.EqualTo(before), "its berth is dredged");

            var remove = new RemoveWallCommand(quay.Id);
            remove.Apply(Em, 2);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(remove.Removed, Is.True);
            Assert.That(Bed(), Is.EqualTo(before).Within(0.01f), "the canal's bed is as it was");
        }

        [Test]
        public void TheBuildingsArePutTogetherOnceForAllTheWallsOfTheirPads()
        {
            House(0f, 0f);
            ulong house;
            using (EntityQuery houses = Em.CreateEntityQuery(typeof(Building))) house = PersistentIds.Of(Em, houses.GetSingletonEntity());
            System.Collections.Generic.HashSet<ulong> standing = null;
            Assert.That(PadWallSystem.Held(Em, new WaterWall { BuildingId = 0 }, ref standing), Is.True, "not looked up yet");
            Assert.That(standing, Is.Null, "and nothing asked for it");
            Assert.That(PadWallSystem.Held(Em, new WaterWall { BuildingId = house }, ref standing), Is.True);
            System.Collections.Generic.HashSet<ulong> first = standing;
            Assert.That(PadWallSystem.Held(Em, new WaterWall { BuildingId = house + 1 }, ref standing), Is.False, "its building is gone");
            Assert.That(standing, Is.SameAs(first));
        }

        [Test]
        public void AnUndoneCanalComesBackUnlessARoadWasBuiltSince()
        {
            int id = Dig(Line(0f, -100f, 0f, 100f)).Built;
            Assert.That(id, Is.GreaterThan(0));
            var remove = new RemoveCanalCommand(id);
            remove.Apply(Em, 2);
            Assert.That(remove.Removed, Is.True);

            Road();
            DigCanalCommand since = Dig(Line(0f, -100f, 0f, 100f), StoodBefore.Read(remove.Stood));
            Assert.That(since.Built, Is.EqualTo(0));
            Assert.That(since.Reason, Is.EqualTo(GroundStanding.BridgeFirst));

            // The same road, had it been there already.
            StoodBefore before = StoodBefore.Read(StoodBefore.Now(Em, WaterworksSession.Current, id).Write());
            Assert.That(Dig(Line(0f, -100f, 0f, 100f), before).Built, Is.EqualTo(id));
        }

        [Test]
        public void ARefusedRestoreOfACanalKeepsItsProofAndWhatStoodThere() // #2006
        {
            int id = Dig(Line(0f, -100f, 0f, 100f)).Built;
            var remove = new RemoveCanalCommand(id);
            remove.Apply(Em, 2);
            var dig = (DigCanalCommand)remove.Remake;
            UndoLedger.Keep(Em, GovernanceActors.LocalPlayer, 2, dig, remove.Stood);
            var undo = new RestoreAreaCanalsCommand(2, new[] { (int)dig.Bank }, new[] { (int)dig.Use }, new[] { dig.Line.Length }, dig.Line, dig.Widths, dig.Depths);

            Entity road = Road();
            undo.Apply(Em, 3);
            Assert.That(undo.Undone, Is.Zero);
            Assert.That(undo.Reason, Is.EqualTo(GroundStanding.BridgeFirst));
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Refused));
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1));

            // The road gone, the same undo digs it again under its old number, once.
            Assert.That(RoadNetworkEditor.Bulldoze(Em, road), Is.True);
            undo.Apply(Em, 4);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Applied));
            Assert.That(WaterworksSession.Current.Canal(id), Is.Not.Null);
            Assert.That(UndoLedger.All(Em), Is.Empty);
            undo.Apply(Em, 5);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Gone));
        }

        [Test]
        public void ARefusedRestoreOfAWallGivesItsRelayingBackOnlyOnceItStands() // #2006
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            budget.Receive("grants:test", 1_000_000_00);
            BuildWallCommand wall = Wall(WallKind.Retaining, Line(0f, -60f, 0f, 60f), Ground + 3f);
            Assert.That(wall.Reason, Is.Null);
            var remove = new RemoveWallCommand(wall.Built);
            remove.Apply(Em, 2);
            Assert.That(remove.Reason, Is.Null);
            var build = (BuildWallCommand)remove.Remake;
            UndoLedger.Keep(Em, GovernanceActors.LocalPlayer, 2, build, StoodBefore.Now(Em, WaterworksSession.Current, wall.Built, 5_000_00).Write());
            var undo = new RestoreAreaWallsCommand(2, new[] { (int)build.Kind }, new[] { build.Type == null ? -1 : (int)build.Type.Value }, new[] { build.Line.Length },
                new[] { build.Top }, new[] { build.Foot }, new[] { build.BandM }, new[] { build.HighSideLeft ? 1 : 0 }, build.Line);

            long before = budget.BalanceCents;
            House(-10f, 0f); // on the ground the terrace would raise
            undo.Apply(Em, 3);
            Assert.That(undo.Undone, Is.Zero);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Refused), undo.Reason);
            Assert.That(budget.BalanceCents, Is.EqualTo(before));
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1));

            using (EntityQuery houses = Em.CreateEntityQuery(typeof(Building))) Em.DestroyEntity(houses);
            undo.Apply(Em, 4);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Applied));
            Assert.That(budget.BalanceCents, Is.EqualTo(before + 5_000_00));
            undo.Apply(Em, 5);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Gone));
            Assert.That(budget.BalanceCents, Is.EqualTo(before + 5_000_00), "once only");
        }

        /// <summary>Ground that climbs from 10 to 14 and 18 m towards +x, as a canal's locks need.</summary>
        sealed class Steps : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    heights[(j << HeightTile.Shift) + i] = gi < 80 ? 10f : gi < 120 ? 14f : 18f;
                }
            }

            public void Dispose()
            {
            }
        }

        [Test]
        public void ACanalLocksUndoRefusedByTheGroundRaisedSinceCanBeTriedAgain() // #2006
        {
            MapSession.Close();
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Steps());
            MapSession.Open(m_Map, "Steps");
            float2 min = m_Map.Definition.Min;
            var dig = new DigCanalCommand(new[] { min + new float2(80f, 768f), min + new float2(1200f, 768f) }, new[] { 12f }, new[] { 2.5f }, CanalBank.Earth, CanalUse.Navigation, true);
            dig.Apply(Em, 1);
            Assert.That(dig.Reason, Is.Null);
            var place = new PlaceCanalLockCommand(dig.Built, min + new float2(800f, 768f));
            place.Apply(Em, 2);
            Assert.That(place.Reason, Is.Null);
            RemoveCanalLockCommand undo = RemoveCanalLockCommand.ForUndo(dig.Built, place.Along, 2);
            UndoLedger.Keep(Em, GovernanceActors.LocalPlayer, 2, undo);

            // The ground beside the stretch after the lock raised far above the old water: without the lock, too deep a cutting.
            TerrainPitGround ground = WaterworksSession.Ground(m_Map);
            var before = new List<(int i, int j, float metres)>();
            for (int j = 64; j < 129; j++)
            for (int i = 92; i < 192; i++)
            {
                if (math.abs(j - 96) < 3) continue;
                before.Add((i, j, ground.Delta(i, j)));
                ground.SetDelta(i, j, 30f);
            }

            undo.Apply(Em, 3);
            Assert.That(undo.Removed, Is.False);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Refused), undo.Reason);
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1));

            foreach ((int i, int j, float metres) in before) ground.SetDelta(i, j, metres);
            undo.Apply(Em, 4);
            Assert.That(undo.Removed, Is.True, undo.Reason);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Applied));
            Assert.That(UndoLedger.All(Em), Is.Empty);
        }

        [Test]
        public void NewWorksSpareTheStandingOnesButMayJoinThem()
        {
            Assert.That(Wall(WallKind.Retaining, Line(0f, -60f, 0f, 60f), Ground + 3f).Reason, Is.Null);
            Assert.That(Dig(Line(-100f, 0f, 100f, 0f)).Built, Is.EqualTo(0), "not through it");
            Assert.That(Wall(WallKind.Levee, Line(4f, -60f, 4f, 60f), Ground + 3f).Built, Is.EqualTo(0), "nor along its foot");
            Assert.That(Wall(WallKind.Retaining, Line(0f, 60f, 0f, 160f), Ground + 3f).Reason, Is.Null, "end to end");
        }

        [Test]
        public void TheGroundBesideARoadOfEvenGradeKeepsItsHouseAndItsPole()
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150f, Ground, 0f), new float3(150f, Ground, 0f)), RoadNetworkEditor.DefaultCrossSection(),
                RoadVerticalMode.ConstantSlopeGraded, TerraformContext.ScenarioEditor, out _, out _);
            Entity pole = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, pole);
            Em.SetComponentData(pole, new UtilityPoint { Position = new float3(-40f, At(-40f, 14f), 14f), Kind = UtilityKind.Power, Rating = 100 });
            House(40f, 20f);
            float house = At(40f, 15f);

            Assert.That(Brush(-150f, 0f, -1f).Reason, Is.Null);
            Assert.That(At(40f, 15f), Is.EqualTo(house).Within(1e-3f), "no ground moves under a house, away from the brush either");
            Assert.That(Em.GetComponentData<UtilityPoint>(pole).Position.y, Is.EqualTo(At(-40f, 14f)).Within(0.05f), "its pole stands on the ground");
        }

        [Test]
        public void AWallOnASharedEdgeIsThePlotsOnItsRight()
        {
            var left = new Rect2(new float2(-10f, 0f), new float2(0f, 1f), new float2(10f, 15f));
            var right = new Rect2(new float2(10f, 0f), new float2(0f, 1f), new float2(10f, 15f));
            float2 south = new float2(0f, -15f), north = new float2(0f, 15f);
            Assert.That(PadWallSystem.AlongEdge(right, south, north), Is.True);
            Assert.That(PadWallSystem.AlongEdge(left, south, north), Is.False);
            Assert.That(PadWallSystem.AlongEdge(left, north, south), Is.True);
            Assert.That(PadWallSystem.AlongEdge(right, north, south), Is.False);
        }

        [Test]
        public void WhatIsAskedBeforehandIsWhatTheBrushThenMoves()
        {
            foreach (TerraformOperation op in new[] { TerraformOperation.Raise, TerraformOperation.Flatten, TerraformOperation.Smooth, TerraformOperation.Restore })
            foreach (int spacing in new[] { 0, TerrainDetail.OneMetre })
            {
                Brush(300f, 300f, 3f, 40f); // something to flatten, smooth and restore
                var brush = new TerraformBrush { Centre = new float2(310f, 300f), Radius = 30f, Strength = 0.5f, Operation = op, TargetHeight = 4f, DetailSpacing = spacing };
                MovedGround moved = GroundMoves.Of(m_Map, brush);
                float[] before = Heights();
                Terraformer.Apply(m_Map, brush, TerraformContext.ScenarioEditor);
                float[] after = Heights();
                for (int k = 0; k < before.Length; k++)
                {
                    Assert.That(moved.At(312f, HeightZ(k)), Is.EqualTo(after[k] - before[k]).Within(0.05f), $"{op} at {spacing}, point {k}");
                }
            }
        }

        // Between the map's own samples too (they lie every 8 m from the corner at -1024), and past the brush's rim.
        static float HeightZ(int k) => 262f + 2.5f * k;

        float[] Heights()
        {
            var h = new float[32];
            for (int k = 0; k < h.Length; k++) h[k] = At(312f, HeightZ(k));
            return h;
        }

        float[] Heights(float x, float z)
        {
            var h = new float[25];
            for (int k = 0; k < h.Length; k++) h[k] = At(x, z + 2.5f * k);
            return h;
        }
    }
}
