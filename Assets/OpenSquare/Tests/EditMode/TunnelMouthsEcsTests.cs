using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The mouths of tunnels on a real (in-memory) map (#1763): every kind of line goes level into a steep hillside without a cutting and down a
    /// ramp in open ground with one, the player turns it either way, and a built mouth is changed as works, saved and left alone in older saves.
    /// </summary>
    public class TunnelMouthsEcsTests
    {
        /// <summary>Level ground at 20 m west of x = 0, and east of it ground given by the metres past there.</summary>
        sealed class Hill : IHeightSource
        {
            readonly Func<float, float> m_Rise;
            public Hill(Func<float, float> rise) => m_Rise = rise;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    heights[(j << HeightTile.Shift) + i] = 20f + m_Rise(map.Min.x + gi * map.CellSize);
                }
            }

            public void Dispose()
            {
            }
        }

        const float West = -150f, East = 300f;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;
        static TerrainMap Map => MapSession.Current;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Tunnel Mouths Test World");
            TunnelOperationsSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GameSetup.Current = m_Setup;
            GroundModel.Current = null;
            m_World.Dispose();
        }

        static void Open(Func<float, float> rise, float size = 1024f) => MapSession.Open(new TerrainMap(MapDefinition.Create(size, size, 2f), new Hill(rise)), "Mouths");

        /// <summary>One in one, 60 m high.</summary>
        static void OpenHillside() => Open(x => math.clamp(x, 0f, 60f));

        static string Rail(RailKind kind, Electrification wires) => RailPresets.DefaultId(kind, 2, wires, RailRules.Current);

        static readonly string[] Lines = { "street", "motorway", "double-track railway", "tram track", "footpath", "cycle track", "maglev", "vacuum tube" };

        /// <summary>The road or track each of them is, looked up when a test runs.</summary>
        static string Preset(string line) => line switch
        {
            "street" => RoadPresets.LocalStreet,
            "motorway" => RoadPresets.Motorway,
            "double-track railway" => Rail(RailKind.Heavy, Electrification.Overhead),
            "tram track" => RoadPresets.TramTrack,
            "footpath" => RoadPresets.Footpath,
            "cycle track" => RoadPresets.CycleTrack,
            "maglev" => Rail(RailKind.Maglev, Electrification.None),
            _ => Rail(RailKind.VacuumTube, Electrification.None),
        };

        /// <summary>A line on the level from the foot of the hill into it, ending under it.</summary>
        static RoadShape Level(MouthApproach asked) => new RoadShape(default, 0f, -(Map.HeightAt(new float2(East, 0f)) - 20f)) { Tunnel = new TunnelWish { ApproachStart = asked } };

        static readonly Bezier3 IntoTheHill = Bezier3.Line(new float3(West, 0, 0), new float3(East, 0, 0));

        /// <summary>Metres of cutting from the hill's foot to the mouth: where the planned tunnel begins.</summary>
        float Mouth(CrossSection section, MouthApproach asked, out RoadPlan plan)
        {
            plan = RoadNetworkEditor.Plan(Em, IntoTheHill, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, shape: Level(asked));
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.None), plan.Tunnel.Problem);
            Assert.That(plan.TunnelStretches.Count, Is.EqualTo(1));
            return math.lerp(West, East, plan.TunnelStretches[0].From);
        }

        [TestCaseSource(nameof(Lines))]
        public void ALevelLineEntersASteepHillsideWithoutACutting(string line)
        {
            OpenHillside();
            CrossSection section = RoadPresets.Get(Preset(line));
            float from = UndergroundTunnels.TunnelFrom(section, TunnelForm.Auto, UndergroundTunnels.OverheadOf(section, default));
            float auto = Mouth(section, MouthApproach.Auto, out RoadPlan plan), cutting = Mouth(section, MouthApproach.Cutting, out RoadPlan cut);
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(auto, Is.EqualTo(1f).Within(1.2f), "at the hill's foot, a metre under the ground");
            Assert.That(cut.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Cutting));
            Assert.That(cutting, Is.EqualTo(from).Within(1f), "as long as the mouth is deep, on a slope of one in one");
            Assert.That(plan.Earthworks.Volume, Is.LessThan(cut.Earthworks.Volume));
        }

        [TestCaseSource(nameof(Lines))]
        public void ALineDownIntoOpenGroundHasACutting(string line)
        {
            Open(_ => 0f, 2048f);
            CrossSection section = RoadPresets.Get(Preset(line));
            const float Half = 900f, Down = 22f;
            float from = UndergroundTunnels.TunnelFrom(section, TunnelForm.Auto, UndergroundTunnels.OverheadOf(section, default));
            Bezier3 ramp = Bezier3.Line(new float3(-Half, 0, 0), new float3(Half, 0, 0));
            RoadPlan Plan(MouthApproach asked) => RoadNetworkEditor.Plan(Em, ramp, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor,
                shape: new RoadShape(default, 0f, -Down) { Tunnel = new TunnelWish { ApproachStart = asked } });
            RoadPlan plan = Plan(MouthApproach.Auto);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.None), plan.Tunnel.Problem);
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Cutting));
            Assert.That(plan.TunnelStretches[0].From * 2f * Half * Down / (2f * Half), Is.EqualTo(from).Within(0.2f), "the mouth is where the bore has its cover");

            RoadPlan straight = Plan(MouthApproach.Straight);
            Assert.That(straight.Issue, Is.EqualTo(RoadPlan.Problem.Tunnel));
            Assert.That(straight.Tunnel.Problem, Is.EqualTo(TunnelMouthPlacing.TooFlat));
        }

        [Test]
        public void ALowCliffIsEnteredAtItsFace([Values(12f, 30f)] float height)
        {
            Open(x => x > 0f ? height : 0f);
            float mouth = Mouth(RoadPresets.Get(Rail(RailKind.Heavy, Electrification.Overhead)), MouthApproach.Auto, out RoadPlan plan);
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(mouth, Is.EqualTo(1f).Within(1.5f));
        }

        // ---- a built mouth ------------------------------------------------------

        void Clock()
        {
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
        }

        void Build(string preset, MouthApproach asked)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, IntoTheHill, RoadPresets.Get(preset), RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _, shape: Level(asked));
            Assert.That(built, Is.GreaterThan(1), RoadNetworkEditor.LastRefusal.ToString());
        }

        /// <summary>The segment whose start is the tunnel's mouth.</summary>
        Entity AtMouth(out float x)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel), typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            x = float.PositiveInfinity;
            foreach (Entity e in all)
            {
                float at = Em.GetComponentData<RoadSegment>(e).Curve.A.x;
                if (at < x) (best, x) = (e, at);
            }

            Assert.That(best, Is.Not.EqualTo(Entity.Null));
            return best;
        }

        long Upkeep()
        {
            long sum = 0;
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel));
            using NativeArray<RoadTunnel> all = q.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
            foreach (RoadTunnel t in all) sum += t.UpkeepPerYearCents;
            return sum;
        }

        [Test]
        public void TheHillsideIsLeftStandingOverAStraightMouth()
        {
            OpenHillside();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), MouthApproach.Auto);
            Entity e = AtMouth(out float x);
            Assert.That(x, Is.EqualTo(1f).Within(1.2f));
            Assert.That(TunnelRunning.Of(Em, e).ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(Map.HeightAt(new float2(5f, 0f)), Is.EqualTo(25f).Within(0.6f), "nothing is cut");
            for (float z = -40f; z <= 40f; z += 8f) Assert.That(Map.HeightAt(new float2(20f, z)), Is.EqualTo(40f).Within(0.1f), $"nor further in, {z} m aside");
            Assert.That(UndergroundTunnels.PortalAtEnd(Em, e, false), Is.True);
        }

        [TestCaseSource(nameof(Lines))]
        public void ABuiltMouthIsTurnedBothWays(string line)
        {
            OpenHillside();
            Build(Preset(line), MouthApproach.Cutting);
            var rules = new TunnelRules();
            Entity e = AtMouth(out float cutting);
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False, "nothing is kept of a mouth in a cutting");
            Assert.That(Map.HeightAt(new float2(2.5f, 0f)), Is.EqualTo(20f).Within(0.6f), "cut open");
            long upkeep = Upkeep();

            Assert.That(RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Cutting, rules).Problem, Is.Not.Null, "like that already");
            TunnelMouthChange auto = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Auto, rules);
            Assert.That(auto.Problem, Is.Null);
            Assert.That(auto.To, Is.EqualTo(MouthApproach.Straight), "what the game picks there");
            TunnelMouthChange change = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules);
            Assert.That(change.Problem, Is.Null);
            Assert.That(change.Cents, Is.GreaterThan(0));
            Assert.That(change.Days, Is.GreaterThan(0));
            RoadNetworkEditor.ChangeMouth(Em, change, rules);

            Entity outer = AtMouth(out float straight);
            Assert.That(cutting - straight, Is.EqualTo(change.Metres).Within(0.1f));
            if (change.Metres > 0f)
            {
                Assert.That(straight, Is.LessThan(3.5f));
                Assert.That(Map.HeightAt(new float2(cutting * 0.6f + 1f, 0f)), Is.GreaterThan(20f + cutting * 0.6f - 0.8f), "the earth is put back");
                Assert.That(Map.HeightAt(new float2(cutting + 10f, 0f)), Is.EqualTo(30f + cutting).Within(0.8f), "behind the old mouth too, where the cutting's end had dug it away");
                Assert.That(Upkeep(), Is.GreaterThan(upkeep));
            }

            Assert.That(TunnelRunning.Of(Em, outer).ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(Em.GetComponentData<RoadTunnel>(outer).PortalStart, Is.Not.EqualTo(TunnelPortalKind.Auto));

            TunnelMouthChange back = RoadNetworkEditor.PlanMouthChange(Em, outer, false, MouthApproach.Cutting, rules);
            Assert.That(back.Problem, Is.Null);
            RoadNetworkEditor.ChangeMouth(Em, back, rules);
            e = AtMouth(out float again);
            Assert.That(again, Is.EqualTo(cutting).Within(1.5f));
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False);
            Assert.That(Map.HeightAt(new float2(2.5f, 0f)), Is.EqualTo(20f).Within(0.8f), "cut open again");
        }

        [Test]
        public void ACompanysTunnelStaysItsOwnWhenItsMouthMoves()
        {
            OpenHillside();
            Build(Preset("double-track railway"), MouthApproach.Cutting);
            var rules = new TunnelRules();
            void Give(Entity e) => OpenSquare.Simulation.Transport.InfrastructureOwners.Give(Em, e, "shuttle");
            foreach (Entity e in TunnelOperationsSystem.TunnelOf(Em, AtMouth(out _)).Segments) Give(e);

            RoadNetworkEditor.ChangeMouth(Em, RoadNetworkEditor.PlanMouthChange(Em, AtMouth(out _), false, MouthApproach.Straight, rules), rules);
            OnlyTheTunnelIsOwned("made longer");
            RoadNetworkEditor.ChangeMouth(Em, RoadNetworkEditor.PlanMouthChange(Em, AtMouth(out _), false, MouthApproach.Cutting, rules), rules);
            OnlyTheTunnelIsOwned("made shorter");

            void OnlyTheTunnelIsOwned(string when)
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
                using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    string owner = OpenSquare.Simulation.Transport.InfrastructureOwners.OwnerOf(Em, e);
                    Assert.That(owner, Is.EqualTo(Em.HasComponent<RoadTunnel>(e) ? "shuttle" : null), when);
                }
            }
        }

        // ---- what the works on a mouth touch ---------------------------------------

        TunnelMouthChange Turn(Entity e, MouthApproach asked) => RoadNetworkEditor.PlanMouthChange(Em, e, false, asked, TunnelRules.Current);

        void House(float x, float z)
        {
            Entity e = Em.CreateEntity(typeof(Building));
            var ground = new Rect2(new float2(x, z), new float2(0f, 1f), new float2(4f, 5f));
            Em.SetComponentData(e, new Building { Plot = ground, Footprint = ground, GroundLevel = Map.HeightAt(new float2(x, z)), Floors = 2, GroundFloorHeight = 3f, UpperFloorHeight = 3f, BasementLevels = 1, BasementLevelHeight = 3f });
        }

        [Test]
        public void AHouseOnGroundTheWorksMoveIsInTheirWay([Values(MouthApproach.Straight, MouthApproach.Cutting)] MouthApproach asked)
        {
            OpenHillside();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), asked == MouthApproach.Straight ? MouthApproach.Cutting : MouthApproach.Straight);
            Entity e = AtMouth(out float x);
            House(7f, 60f);
            Assert.That(Turn(e, asked).Problem, Is.Null, "far off");
            House(7f, 14f);
            TunnelMouthChange change = Turn(e, asked);
            Assert.That(change.Metres, Is.GreaterThan(3f));
            Assert.That(change.Problem, Is.EqualTo("Buildings are in the way."), "beside the track, on the slope");
        }

        [Test]
        public void ARampSteeperThanATunnelMayBeStaysInTheOpen([Values(0.09f, 0.04f)] float slope)
        {
            // Down along the ground to the hill's foot and on into the hill, as steeply as a street may be but, at 9 %, not its tunnel.
            Open(x => x < 0f ? -x * slope : math.min(x, 60f));
            GameSetup.Current.Cheats = Cheats.IgnoreDesignRules;   // such a tunnel is built with the design rules off alone
            var shape = new RoadShape(default, 0f, 20f - slope * East - Map.HeightAt(new float2(East, 0f))) { Tunnel = new TunnelWish { ApproachStart = MouthApproach.Cutting } };
            int built = RoadNetworkEditor.BuildRoad(Em, IntoTheHill, RoadPresets.Get(RoadPresets.LocalStreet), RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _, shape: shape);
            Assert.That(built, Is.GreaterThan(1), RoadNetworkEditor.LastRefusal.ToString());
            Entity e = AtMouth(out _);
            TunnelMouthChange change = Turn(e, MouthApproach.Straight);
            Assert.That(change.Metres, Is.GreaterThan(3f));
            Assert.That(change.Problem, Is.Null, "no limit with the design rules off");
            GameSetup.Current.Cheats = Cheats.None;
            Assert.That(Turn(e, MouthApproach.Straight).Problem, Is.EqualTo(slope > 0.07f ? TunnelSafety.TooSteepRoad : null));
        }

        [Test]
        public void TheEarthPutBackMayNotBuryATrackBesideIt()
        {
            OpenHillside();
            string track = Rail(RailKind.Heavy, Electrification.Overhead);
            Build(track, MouthApproach.Cutting);
            Entity e = AtMouth(out _);
            Assert.That(Turn(e, MouthApproach.Straight).Problem, Is.Null);
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(West, 0, 16), new float3(East, 0, 16)), RoadPresets.Get(track), RoadVerticalMode.ConstantSlopeTunnel,
                TerraformContext.ScenarioEditor, out _, out _, shape: Level(MouthApproach.Cutting));
            Assert.That(built, Is.GreaterThan(1), RoadNetworkEditor.LastRefusal.ToString());
            Assert.That(Turn(e, MouthApproach.Straight).Problem, Does.Contain("bury"));
        }

        [Test]
        public void ACuttingMayNotTakeTheGroundFromUnderAStreet()
        {
            OpenHillside();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), MouthApproach.Straight);
            Entity e = AtMouth(out _);
            Assert.That(Turn(e, MouthApproach.Cutting).Problem, Is.Null);
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(8, 0, 14), new float3(8, 0, 90)), RoadPresets.Get(RoadPresets.LocalStreet), RoadVerticalMode.FollowTerrain,
                TerraformContext.ScenarioEditor, out _, out _);
            Assert.That(built, Is.GreaterThan(0), RoadNetworkEditor.LastRefusal.ToString());
            Assert.That(Turn(e, MouthApproach.Cutting).Problem, Does.Contain("from under it"));
        }

        [Test]
        public void ATunnelBuiltOnIsCheckedAgainstWhatLiesBelow([Values(UndergroundKind.UtilityLine, UndergroundKind.Gallery)] UndergroundKind kind)
        {
            OpenHillside();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), MouthApproach.Cutting);
            Entity e = AtMouth(out _);
            TunnelMouthChange free = Turn(e, MouthApproach.Straight);
            Assert.That(free.Problem, Is.Null);
            const string Key = "99 mouth test";
            UndergroundIndex.Register(Key, (em, into) => into.Add(new UndergroundVolume(new UndergroundOwner(kind, 987654321), new System.Numerics.Vector3(5f, 19f, -30f), new System.Numerics.Vector3(5f, 19f, 30f), 0.6f, 0.6f)), kind);
            try
            {
                TunnelMouthChange change = Turn(e, MouthApproach.Straight);
                if (kind == UndergroundKind.UtilityLine)
                {
                    Assert.That(change.Problem, Is.Null);
                    Assert.That(change.Cents, Is.GreaterThan(free.Cents), "it is moved, as for a new tunnel");
                }
                else
                {
                    Assert.That(change.Problem, Is.EqualTo("Runs into a utility gallery."));
                }
            }
            finally
            {
                UndergroundIndex.Unregister(Key);
            }
        }

        [Test]
        public void ThePriceOfTheOtherEntranceStaysAsItWas()
        {
            Open(x => math.clamp(math.min(x, 200f - x), 0f, 60f));
            var shape = new RoadShape(default, 0f, 0f)
            {
                Tunnel = new TunnelWish { ApproachStart = MouthApproach.Straight, ApproachEnd = MouthApproach.Straight, PortalStart = TunnelPortalKind.Headwall, PortalEnd = TunnelPortalKind.Headwall },
            };
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150, 0, 0), new float3(350, 0, 0)), RoadPresets.Get(Rail(RailKind.Heavy, Electrification.Overhead)),
                RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _, shape: shape);
            Assert.That(built, Is.GreaterThan(1), RoadNetworkEditor.LastRefusal.ToString());
            long entrances = Entrances();
            Assert.That(entrances, Is.GreaterThan(0), "known in the scenario editor too, where nothing is charged");
            foreach (MouthApproach asked in new[] { MouthApproach.Cutting, MouthApproach.Straight, MouthApproach.Cutting, MouthApproach.Straight })
            {
                TunnelMouthChange change = Turn(AtMouth(out _), asked);
                Assert.That(change.Problem, Is.Null);
                Assert.That(change.Metres, Is.GreaterThan(3f));
                RoadNetworkEditor.ChangeMouth(Em, change, TunnelRules.Current);
                Assert.That(Entrances(), Is.EqualTo(entrances).Within(entrances / 50), $"two entrances, {asked}");
            }

            long Entrances()
            {
                long sum = 0;
                using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel));
                using NativeArray<RoadTunnel> all = q.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
                foreach (RoadTunnel t in all) sum += t.PortalsCents;
                return sum;
            }
        }

        [Test]
        public void WhatLiesUnderTheRoadBeforeAMouthStaysInTheTunnelBuiltThere()
        {
            OpenHillside();
            Build(RoadPresets.LocalStreet, MouthApproach.Cutting);
            Entity e = AtMouth(out _), before = Entity.Null;
            long plain = Turn(e, MouthApproach.Straight).Cents;
            foreach (NodeSegment arm in Em.GetBuffer<NodeSegment>(Em.GetComponentData<RoadSegment>(e).Start, true))
            {
                if (arm.Segment != e) before = arm.Segment;
            }

            CrossSection street = SegmentCrossSection.Read(Em, before);
            Assert.That(BoreLines.Of(street).Has(BoreLine.CableTv), Is.False);
            SegmentCrossSection.Write(Em, before, BoreLines.With(street, BoreLine.CableTv, true));
            TunnelMouthChange change = Turn(e, MouthApproach.Straight);
            Assert.That(change.Problem, Is.Null);
            Assert.That(change.Cents, Is.GreaterThan(plain), "it is laid through the tunnel");
            RoadNetworkEditor.ChangeMouth(Em, change, TunnelRules.Current);
            Assert.That(BoreLines.Of(SegmentCrossSection.Read(Em, AtMouth(out _))).Has(BoreLine.CableTv), Is.True);
        }

        [Test]
        public void ALineThatMayNotLieInTheTunnelKeepsTheMouthAsItIs()
        {
            OpenHillside();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), MouthApproach.Cutting);
            Entity e = AtMouth(out _);
            foreach (NodeSegment arm in Em.GetBuffer<NodeSegment>(Em.GetComponentData<RoadSegment>(e).Start, true).ToNativeArray(Allocator.Temp))
            {
                if (arm.Segment != e) SegmentCrossSection.Write(Em, arm.Segment, BoreLines.With(SegmentCrossSection.Read(Em, arm.Segment), BoreLine.Gas, true));
            }

            Assert.That(Turn(e, MouthApproach.Straight).Problem, Does.StartWith("A gas main may not lie beside the traffic."));
        }

        [Test]
        public void TheGamePicksTheMouthsAtAJunctionBetweenTwoTunnels()
        {
            // Two paths meet on the level.
            RoadPlan plan = ThroughTwoHills(RoadPresets.Footpath);
            Assert.That(plan.Junctions, Is.EqualTo(1));
            Assert.That(plan.TunnelStretches.Count, Is.EqualTo(2));
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Cutting), "the first mouth, as asked");
            Assert.That(plan.TunnelStretches[0].Run.ApproachEnd, Is.EqualTo(MouthApproach.Straight), "the ground's pick");
            Assert.That(plan.TunnelStretches[1].Run.ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(plan.TunnelStretches[1].Run.ApproachEnd, Is.EqualTo(MouthApproach.Cutting), "the last mouth, as asked");
        }

        [Test]
        public void AStreetDipsUnderTheOneBetweenTwoTunnels()
        {
            // A street drawn in tunnel mode goes under the streets it meets: its underpass is a tunnel between those of the hills.
            RoadPlan plan = ThroughTwoHills(RoadPresets.LocalStreet);
            Assert.That((plan.Junctions, plan.GradeSeparations), Is.EqualTo((0, 1)));
            Assert.That(plan.TunnelStretches.Count, Is.EqualTo(3));
            Assert.That(math.lerp(-400f, 400f, (plan.TunnelStretches[1].From + plan.TunnelStretches[1].To) * 0.5f), Is.EqualTo(0f).Within(3f), "right under the street");
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Cutting), "the first mouth, as asked");
            Assert.That(plan.TunnelStretches[2].Run.ApproachEnd, Is.EqualTo(MouthApproach.Cutting), "the last mouth, as asked");
        }

        /// <summary>A line through two hills, planned to have cuttings at its ends, across another of its preset through the valley between them.</summary>
        RoadPlan ThroughTwoHills(string preset)
        {
            static float Peak(float x) => math.clamp(math.min(x, 200f - x), 0f, 60f);
            Open(x => Peak(x + 260f) + Peak(x - 60f));
            CrossSection section = RoadPresets.Get(preset);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -100), new float3(0, 0, 100)), section, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _), Is.GreaterThan(0));
            var shape = new RoadShape(default, 0f, 0f) { Tunnel = new TunnelWish { ApproachStart = MouthApproach.Cutting, ApproachEnd = MouthApproach.Cutting } };
            RoadPlan plan = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, shape: shape);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.None), plan.Tunnel.Problem);
            return plan;
        }

        [Test]
        public void TheWorksTakeTheirDaysAtTheGamesPace()
        {
            OpenHillside();
            Clock();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), MouthApproach.Cutting);
            var rules = new TunnelRules();
            Entity e = AtMouth(out float cutting);
            GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Realistic;
            int realistic = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules).Days;
            GameSetup.Current = new GameSetup();
            TunnelMouthChange change = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules);
            Assert.That(change.Days, Is.LessThanOrEqualTo(realistic));
            TunnelOperationsSystem.ChangeApproach(Em, change, rules);
            Assert.That(AtMouth(out float during), Is.EqualTo(e));
            Assert.That(during, Is.EqualTo(cutting), "traffic runs on over the old way");
            Assert.That(RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules).Problem, Is.Not.Null, "it is being changed");

            TunnelOperationsSystem.Step(Em, Start + (change.Days - 1) * GameCalendar.MsPerDay, 1u, rules, null);
            AtMouth(out during);
            Assert.That(during, Is.EqualTo(cutting));
            TunnelOperationsSystem.Step(Em, Start + change.Days * GameCalendar.MsPerDay, 1u, rules, null);
            Entity outer = AtMouth(out float after);
            Assert.That(after, Is.LessThan(cutting - 3f));
            Assert.That(TunnelRunning.Of(Em, outer).ApproachStartUntilMs, Is.Zero);
        }

        [Test]
        public void WorksThatCannotBeDoneAnyMoreArePaidBack()
        {
            OpenHillside();
            Clock();
            Build(RoadPresets.LocalStreet, MouthApproach.Cutting);
            Entity e = AtMouth(out float cutting);
            double spent = GameSession.RoadSpent;
            var command = new SetTunnelMouthCommand(Em.GetComponentData<RoadSegment>(e).Curve.A, MouthApproach.Straight);
            command.Apply(Em, 0);
            Assert.That(command.Refusal, Is.Null);
            Assert.That(GameSession.RoadSpent, Is.GreaterThan(spent), "paid at once");
            TunnelRunning running = TunnelRunning.Of(Em, e);
            Assert.That(running.ApproachStartPaidCents / 100.0, Is.EqualTo(GameSession.RoadSpent - spent).Within(0.01));

            // The rules ask for a steeper hillside by the time the works end.
            var steeper = new TunnelRules();
            steeper.Mouths.Set("straight_from", 5.0);
            steeper.Mouths.Set("straight_least", 5.0);
            TunnelOperationsSystem.Step(Em, running.ApproachStartUntilMs, 1u, steeper, null);
            Assert.That(AtMouth(out float after), Is.EqualTo(e));
            Assert.That(after, Is.EqualTo(cutting), "as it was");
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False);
            Assert.That(GameSession.RoadSpent, Is.EqualTo(spent).Within(0.01), "and paid back");
        }

        [Test]
        public void MouthsAreSavedAndOlderSavesKeepTheirs()
        {
            OpenHillside();
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelRunningSaveSection(), new TunnelBoresSaveSection(), new TunnelMouthsSaveSection() };
            Build(RoadPresets.LocalStreet, MouthApproach.Cutting);
            AtMouth(out float cutting);
            List<Core.Saving.SaveChunk> old = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
            Assert.That(old.Exists(c => c.Id == "core.tunnel-mouths"), Is.False, "a city without a straight mouth saves as before");
            Load(old, cutting, MouthApproach.Auto);

            var rules = new TunnelRules();
            RoadNetworkEditor.ChangeMouth(Em, RoadNetworkEditor.PlanMouthChange(Em, AtMouth(out _), false, MouthApproach.Straight, rules), rules);
            AtMouth(out float straight);
            List<Core.Saving.SaveChunk> saved = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
            Assert.That(saved.Exists(c => c.Id == "core.tunnel-mouths"), Is.True);
            Load(saved, straight, MouthApproach.Straight);

            void Load(List<Core.Saving.SaveChunk> chunks, float at, MouthApproach approach)
            {
                World mine = m_World;
                using var other = new World("Tunnel Mouths Load World");
                Core.Saving.WorldSaver.Restore(other.EntityManager, chunks, sections, new List<string>());
                m_World = other;
                try
                {
                    Entity e = AtMouth(out float x);
                    Assert.That(x, Is.EqualTo(at).Within(0.01f), "where it was built");
                    Assert.That(TunnelRunning.Of(Em, e).ApproachStart, Is.EqualTo(approach));
                }
                finally
                {
                    m_World = mine;
                }
            }
        }

        [Test]
        public void ARulesetMovesTheNumbers()
        {
            SimClock clock = SimClock.Create(7, Start);
            using Ruleset mine = Ruleset.FromSource("a.mod", "return { id = 'x', tunnels = { mouths = { straight_from = 0.7, built_out = 25 } } }", "r.lua", clock);
            Assert.That(mine.Tunnels.Mouths.StraightFrom, Is.EqualTo(0.7f));
            Assert.That(mine.Tunnels.Mouths.BuiltOut(DigMethod.TunnelBoring), Is.EqualTo(25f));
            Assert.That(mine.Tunnels.Mouths.Cover, Is.EqualTo(new TunnelMouthRules().Cover), "left out: the game's own");
            Assert.Throws<ScriptException>(() => Ruleset.FromSource("a.mod", "return { id = 'x', tunnels = { mouths = { strait_from = 1 } } }", "r.lua", clock));
        }

        [Test]
        public void ATunnelStillBeingDugIsToldFromNoTunnelAtAll()
        {
            OpenHillside();
            Build(RoadPresets.LocalStreet, MouthApproach.Straight);
            Entity e = AtMouth(out _);
            float3 mouth = Em.GetComponentData<RoadSegment>(e).Curve.A;
            var rules = new TunnelRules();
            Assert.That(TunnelOperationsSystem.FindEntrance(Em, mouth, 100f, rules, out _), Is.True);
            Assert.That(TunnelOperationsSystem.BeingDugNear(Em, mouth, 100f), Is.False);

            RoadTunnel how = Em.GetComponentData<RoadTunnel>(e);
            how.WorksDays = 30;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.FindEntrance(Em, mouth, 100f, rules, out _), Is.False, "it has no entrance to change yet");
            Assert.That(TunnelOperationsSystem.BeingDugNear(Em, mouth, 100f), Is.True);
            Assert.That(TunnelOperationsSystem.BeingDugNear(Em, mouth - new float3(200f, 0f, 0f), 100f), Is.False, "far from it");
        }

        [Test]
        public void TheCommandRefusesWhatTheGroundCannotGive()
        {
            Open(x => math.clamp(x * 0.15f, 0f, 60f));
            Build(RoadPresets.LocalStreet, MouthApproach.Auto);
            Entity e = AtMouth(out _);
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False, "a gentle rise gets its cutting");
            var command = new SetTunnelMouthCommand(Em.GetComponentData<RoadSegment>(e).Curve.A, MouthApproach.Straight);
            command.Apply(Em, 0);
            Assert.That(command.Applied, Is.False);
            Assert.That(command.Refusal, Is.EqualTo(TunnelMouthPlacing.TooFlat));
        }
    }
}
