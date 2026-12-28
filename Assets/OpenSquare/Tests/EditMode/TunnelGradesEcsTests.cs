using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The slopes of tunnels in a city (#1763): every kind of road and track is built flat, on a gentle ramp and on
    /// one at its limit, and refused with the reason just beyond; one drag dives under what stands in the way.
    /// </summary>
    public class TunnelGradesEcsTests
    {
        const float Ground = 40f;

        sealed class Flat : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int i = 0; i < heights.Length; i++) heights[i] = Ground;
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;
        TunnelRules m_Rules;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            m_Rules = TunnelRules.Current;
            GameSetup.Current = new GameSetup();
            TunnelRules.Current = new TunnelRules();
            Again();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            RoadEngineering.Reset();
            GameSetup.Current = m_Setup;
            TunnelRules.Current = m_Rules;
            m_World?.Dispose();
            m_World = null;   // one instance runs every test: the next one's Again() disposes what is here
        }

        /// <summary>An empty flat map.</summary>
        void Again()
        {
            MapSession.Close();
            m_World?.Dispose();
            m_World = new World("Tunnel Grades Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
        }

        /// <summary>Every family of road, path and track.</summary>
        static readonly string[] Families =
        {
            "local street", "avenue", "trolleybus avenue", "bus rapid transit", "bus road", "motorway", "slip road", "tram track",
            "footpath", "cycle track", "stairs", "light rail", "metro", "commuter", "heavy", "high speed", "rack", "maglev", "vacuum tube",
        };

        static CrossSection Rail(RailKind kind, Electrification wires) => RoadPresets.Get(RailPresets.DefaultId(kind, 2, wires, RailRules.Current));

        static CrossSection Section(string family)
        {
            switch (family)
            {
                case "local street": return RoadPresets.Get(RoadPresets.LocalStreet);
                case "avenue": return RoadPresets.Get(RoadPresets.Avenue);
                case "trolleybus avenue": return RoadPresets.Get(RoadPresets.TrolleybusAvenue);
                case "bus rapid transit": return RoadPresets.Get(RoadPresets.BusRapidTransitAvenue);
                case "bus road":
                    CrossSection buses = RoadPresets.Get(RoadPresets.LocalStreet);
                    for (int i = 0; i < buses.Lanes.Count; i++)
                    {
                        LaneSpec lane = buses.Lanes[i];
                        if (lane.Type != LaneType.Driving) continue;
                        lane.Type = LaneType.Bus;
                        buses.Lanes[i] = lane;
                    }

                    return buses;
                case "motorway": return RoadPresets.Get(RoadPresets.Motorway);
                case "slip road": return RoadPresets.Get(RoadPresets.SlipRoad);
                case "tram track": return RoadPresets.Get(RoadPresets.TramTrack);
                case "footpath": return RoadPresets.Get(RoadPresets.Footpath);
                case "cycle track": return RoadPresets.Get(RoadPresets.CycleTrack);
                case "stairs": return RoadPresets.Get(RoadPresets.Stairs);
                case "light rail": return Rail(RailKind.LightRail, Electrification.Overhead);
                case "metro": return Rail(RailKind.Metro, Electrification.ThirdRail);
                case "commuter": return Rail(RailKind.Commuter, Electrification.Overhead);
                case "heavy": return Rail(RailKind.Heavy, Electrification.Overhead);
                case "high speed": return Rail(RailKind.HighSpeed, Electrification.Overhead);
                case "rack": return Rail(RailKind.Rack, Electrification.Overhead);
                case "maglev": return Rail(RailKind.Maglev, Electrification.None);
                default: return Rail(RailKind.VacuumTube, Electrification.None);
            }
        }

        /// <summary>How deep the lines go: well into a tunnel, also for a tall section.</summary>
        static float Deep(CrossSection section) => math.max(14f, UndergroundTunnels.TunnelFrom(section) + 2f);

        /// <summary>The steepest ramp down to <see cref="Deep"/> of a section: a short one where what is in the tunnel (of a railway, all of it) stays short enough.</summary>
        static float Limit(CrossSection section)
        {
            GradeLimits l = UndergroundTunnels.GradesOf(section);
            float drop = Deep(section) - (section.Network == TrackNetwork.Rail ? 0f : UndergroundTunnels.TunnelFrom(section));
            return l.HasShort && drop / l.Short <= l.ShortLength ? l.Short : l.Normal;
        }

        /// <summary>A line of the grade given down to <see cref="Deep"/>, or level there for 0.</summary>
        static (Bezier3 curve, RoadShape shape) Line(CrossSection section, float grade)
        {
            float deep = Deep(section), half = (grade > 0f ? deep / grade : 400f) * 0.5f;
            return (Bezier3.Line(new float3(-half, Ground, 0), new float3(half, Ground, 0)), new RoadShape(BridgeStyle.Auto, grade > 0f ? 0f : -deep, -deep));
        }

        RoadPlan Plan(CrossSection section, float grade)
        {
            (Bezier3 curve, RoadShape shape) = Line(section, grade);
            return RoadNetworkEditor.Plan(Em, curve, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: shape);
        }

        static string Say(RoadPlan plan) => plan.Issue + " " + plan.Tunnel.Problem;

        int Tunnels()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel));
            return q.CalculateEntityCount();
        }

        void Builds(CrossSection section, float grade, string what)
        {
            Again();
            RoadPlan plan = Plan(section, grade);
            Assert.That(plan.Valid, Is.True, what + ": " + Say(plan));
            if (grade > 0f) Assert.That(plan.Grade, Is.EqualTo(grade).Within(0.001f), what);
            (Bezier3 curve, RoadShape shape) = Line(section, grade);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, curve, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor,
                out _, out _, shape: shape), Is.GreaterThan(0), what + ": " + RoadNetworkEditor.LastRefusal);
            Assert.That(Tunnels(), Is.GreaterThan(0), what + " is a tunnel");
        }

        [TestCaseSource(nameof(Families))]
        public void EachFamilyIsBuiltFlatGentleAndAtItsLimitAndRefusedBeyond(string family)
        {
            CrossSection section = Section(family);
            GradeLimits limits = UndergroundTunnels.GradesOf(section);
            Assert.That(limits.Known, Is.True);
            Builds(section, 0f, "flat");
            Builds(section, limits.Gentle, "gentle");
            Builds(section, limits.Normal * 0.999f, "at the limit for any length");
            Builds(section, Limit(section) * 0.999f, "the steepest ramp");

            Again();
            RoadPlan beyond = Plan(section, Limit(section) * 1.02f + 0.002f);
            Assert.That(beyond.Valid, Is.False, "beyond the limit");
            Assert.That(beyond.Issue == RoadPlan.Problem.TooSteep || (beyond.Issue == RoadPlan.Problem.Tunnel && TunnelSafety.IsGrade(beyond.Tunnel.Problem)), Is.True, Say(beyond));
            Assert.That(RoadPlanText.Why(beyond, section), Is.Not.Empty);
        }

        /// <summary>A street across the way of a line drawn along x.</summary>
        void Street(string preset = RoadPresets.LocalStreet, float x = 0f) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(x, Ground, -200), new float3(x, Ground, 200)), RoadPresets.Get(preset),
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _), Is.GreaterThan(0));

        RoadPlan Drag(CrossSection section, float length, RampSlope slope = RampSlope.Auto)
        {
            var shape = new RoadShape(BridgeStyle.Auto);
            shape.Tunnel.Ramps = slope;
            return RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-length * 0.5f, Ground, 0), new float3(length * 0.5f, Ground, 0)), section,
                RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: shape);
        }

        [TestCase("local street", 700f)]
        [TestCase("avenue", 700f)]
        [TestCase("bus road", 700f)]
        [TestCase("tram track", 700f)]
        [TestCase("footpath", 400f)]
        [TestCase("cycle track", 400f)]
        [TestCase("light rail", 900f)]
        [TestCase("metro", 1200f)]
        [TestCase("commuter", 2000f)]
        [TestCase("heavy", 3000f)]
        [TestCase("high speed", 2400f)]
        public void OneDragDivesUnderAStreet(string family, float length)
        {
            Street();
            CrossSection section = Section(family);
            RoadPlan plan = Drag(section, length);
            Assert.That(plan.Valid, Is.True, Say(plan));
            Assert.That((plan.Dip.Needed, plan.Dip.Fits), Is.EqualTo((true, true)));
            Assert.That((plan.GradeSeparations, plan.Junctions), Is.EqualTo((1, 0)), "under it, no junction");
            Assert.That(plan.Grade, Is.LessThanOrEqualTo(plan.Grades.Normal + 1e-3f), "with room, no steeper than anywhere");
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-length * 0.5f, Ground, 0), new float3(length * 0.5f, Ground, 0)), section,
                RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _), Is.GreaterThan(0), RoadNetworkEditor.LastRefusal.ToString());
            Assert.That(Tunnels(), Is.GreaterThan(0));
        }

        [Test]
        public void ARoadDivesUnderARailway()
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, Ground, -300), new float3(0, Ground, 300)), Section("commuter"),
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _), Is.GreaterThan(0));
            RoadPlan plan = Drag(Section("local street"), 700f);
            Assert.That(plan.Valid, Is.True, Say(plan));
            Assert.That((plan.GradeSeparations, plan.Junctions), Is.EqualTo((1, 0)));
        }

        [Test]
        public void TheStreetLiesRightOnTheRoofOfAnUnderpass()
        {
            Street();
            RoadPlan plan = Drag(Section("local street"), 500f);
            Assert.That(plan.Valid, Is.True, Say(plan));
            Assert.That(plan.StreetRoof, Is.True);
            Assert.That(plan.DipFrom, Is.LessThan(UndergroundTunnels.TunnelFrom(Section("local street")) - 1f), "well over a metre less to go down");
            Assert.That(plan.Tunnel.Cost, Is.GreaterThan(0), "and it is paid for");

            // A bored tunnel keeps its ground over it.
            var bored = new RoadShape(BridgeStyle.Auto);
            RoadPlan deep = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-900, Ground, 0), new float3(900, Ground, 0)), Section("local street"),
                RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, dig: DigMethod.TunnelBoring, shape: bored);
            Assert.That(deep.StreetRoof, Is.False);
        }

        [Test]
        public void TheSlopeChosenIsTheSlopeOfTheRamps()
        {
            Street();
            CrossSection street = Section("local street");
            float gentle = Drag(street, 900f, RampSlope.Gentle).Grade, normal = Drag(street, 900f, RampSlope.Normal).Grade, steep = Drag(street, 900f, RampSlope.Steep).Grade;
            GradeLimits l = UndergroundTunnels.GradesOf(street);
            Assert.That(gentle, Is.EqualTo(l.Gentle * TunnelGrades.Share).Within(0.002f));
            Assert.That(normal, Is.EqualTo(l.Normal * TunnelGrades.Share).Within(0.002f));
            Assert.That(steep, Is.EqualTo(l.Short * TunnelGrades.Share).Within(0.002f));
        }

        [Test]
        public void ADragTooShortSaysHowMuchRoomTheRampsNeed()
        {
            Street();
            // No level crossing with a metro, and no room under the street: the message tells why it did not dive.
            RoadPlan plan = Drag(Section("metro"), 120f);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.LevelCrossing));
            Assert.That((plan.Dip.Needed, plan.Dip.Fits), Is.EqualTo((true, false)));
            Assert.That(plan.Dip.Before, Is.GreaterThan(60f));
            Assert.That(RoadPlanText.Why(plan, Section("metro")), Does.Contain(((int)math.ceil(plan.Dip.Before)).ToString()));
        }

        [Test]
        public void TwoPathsMeetOnTheLevelAndAMapsRoadsStayAsMapped()
        {
            Street(RoadPresets.Footpath);
            RoadPlan paths = Drag(Section("cycle track"), 300f);
            Assert.That((paths.Dip.Needed, paths.Junctions), Is.EqualTo((false, 1)));
            Again();
            Street();
            Assert.That(RoadNetworkEditor.AllowingSystemLinks(() => Drag(Section("local street"), 500f)).Dip.Needed, Is.False);
        }

        [Test]
        public void AGaugeChangerIsHeldToTheMainLineItStandsIn()
        {
            CrossSection changer = RoadPresets.Get(GaugeChangers.BaseId);
            Assert.That(RoadNetworkEditor.LineGrade(changer), Is.EqualTo(RailRules.Current.Kind(RailKind.Heavy).MaxGrade));
        }

        [Test]
        public void ARulesetSetsTheSlopes()
        {
            using Ruleset mod = Ruleset.FromSource("a.mod", "return { id = 'x', tunnels = { road_short_max_grade = 0.09, road_short_ramp_length = 120, " +
                "road_gentle_grade = 0.02, rail_short_ramp_times = 1.5, underpass_cover = 0.8, uses = { metro = { short_max_grade = 0.05, short_ramp_length = 200, gentle_grade = 0.01 } } } }",
                "r.lua", SimClock.Create(7, 0));
            GradeLimits road = TunnelGrades.For(TunnelUse.Road, 0.12f, mod.Tunnels), metro = TunnelGrades.For(TunnelUse.Metro, 0.04f, mod.Tunnels);
            Assert.That((road.Short, road.ShortLength, road.Gentle), Is.EqualTo((0.09f, 120f, 0.02f)));
            Assert.That((metro.Short, metro.ShortLength, metro.Gentle), Is.EqualTo((0.05f, 200f, 0.01f)));
            Assert.That(mod.Tunnels.UnderpassCover, Is.EqualTo(0.8f).Within(1e-4f));
            Assert.That(mod.Tunnels.RailShortRampTimes, Is.EqualTo(1.5f).Within(1e-4f));
        }

        [Test]
        public void ARailwayOnTheGroundMayNotBeAsSteepAsAShortRamp()
        {
            CrossSection line = Section("commuter");
            GradeLimits l = UndergroundTunnels.GradesOf(line);
            float grade = (l.Normal + l.Short) * 0.5f;
            RoadPlan On(float length, float end, RoadVerticalMode mode) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(0, Ground, 0), new float3(length, Ground, 0)), line,
                mode, TerraformContext.Game, shape: new RoadShape(BridgeStyle.Auto, 0f, end));
            float shallow = UndergroundTunnels.TunnelFrom(line) * 0.5f, deep = Deep(line);
            Assert.That(On(shallow / grade, -shallow, RoadVerticalMode.ConstantSlopeTunnel).Issue, Is.EqualTo(RoadPlan.Problem.TooSteep), "a cutting that reaches no tunnel");
            RoadPlan ramp = On(deep / grade, -deep, RoadVerticalMode.ConstantSlopeTunnel);
            Assert.That(ramp.Valid, Is.True, "the ramp to a tunnel: " + Say(ramp));

            // Built, and drawn on from its end at the same slope until it is longer than a short ramp.
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, Ground, 0), new float3(deep / grade, Ground, 0)), line, RoadVerticalMode.ConstantSlopeTunnel,
                TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(BridgeStyle.Auto, 0f, -deep)), Is.GreaterThan(0));
            float more = l.ShortLength - deep / grade + 60f, from = deep / grade;
            RoadPlan on = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(from, Ground - deep, 0), new float3(from + more, Ground, 0)), line, RoadVerticalMode.ConstantSlopeTunnel,
                TerraformContext.Game, shape: new RoadShape(BridgeStyle.Auto, -deep, -deep - more * grade));
            Assert.That(on.Issue, Is.EqualTo(RoadPlan.Problem.TooSteep), "each piece drawn does not get a new length: " + Say(on));
        }

        [Test]
        public void AMapsTunnelSteeperThanANewOneIsLaidAsMapped()
        {
            // A motorway of 4 % at most, as the rulesets have it (without one every class may climb 10 %), mapped at 4.6 % into a tunnel.
            RoadEngineering.Set(c => c == RoadClass.Motorway ? (0.04f, 5f) : ((float, float)?)null);
            CrossSection motorway = Section("motorway");
            (Bezier3 curve, RoadShape shape) = Line(motorway, 0.046f);
            RoadPlan Mapped() => RoadNetworkEditor.WithImportCurve(10_000f, false, () => RoadNetworkEditor.Plan(Em, curve, motorway, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, shape: shape));
            Assert.That(Mapped().Issue, Is.EqualTo(RoadPlan.Problem.TooSteep), "over its class's limit, as on the ground: the import then builds it over the limit");
            RoadPlan built = RoadNetworkEditor.WithImportOverLimit(Mapped);
            Assert.That(built.Valid, Is.True, Say(built));
            Assert.That(built.OverLimit, Is.EqualTo(RoadPlan.Problem.TooSteep));
            Assert.That(Plan(motorway, 0.046f).Valid, Is.False, "the player's own is refused");
        }

        [Test]
        public void ARulesetWithAStricterLimitOfItsOwnHasNoSteeperRamps()
        {
            using Ruleset mod = Ruleset.FromSource("a.mod", "return { id = 'x', tunnels = { road_max_grade = 0.03, uses = { metro = { max_grade = 0.03 }, tram = { gentle_grade = 0.02 } } } }",
                "r.lua", SimClock.Create(7, 0));
            Assert.That(TunnelGrades.For(TunnelUse.Road, 0.12f, mod.Tunnels).HasShort, Is.False);
            Assert.That(TunnelGrades.For(TunnelUse.Road, 0.12f, mod.Tunnels).Normal, Is.EqualTo(0.03f));
            Assert.That(TunnelGrades.For(TunnelUse.Metro, 0.04f, mod.Tunnels, rubberTyred: true).Short, Is.EqualTo(0.03f), "nor on tyres");
            Assert.That(TunnelGrades.For(TunnelUse.Tram, 0.12f, mod.Tunnels).Short, Is.EqualTo(0.10f), "one that says nothing of the limit keeps the game's");
            using Ruleset both = Ruleset.FromSource("b.mod", "return { id = 'y', tunnels = { road_max_grade = 0.03, road_short_max_grade = 0.04 } }", "r.lua", SimClock.Create(7, 0));
            Assert.That(TunnelGrades.For(TunnelUse.Road, 0.12f, both.Tunnels).Short, Is.EqualTo(0.04f));
        }

        [Test]
        public void ATracksTunnelTooSteepForAnotherKindOfRailwayDoesNotBecomeOne()
        {
            CrossSection metro = Section("metro"), heavy = Section("heavy");
            Assert.That(UndergroundTunnels.GradesOf(heavy).Short, Is.LessThan(0.035f), "a main line climbs less");
            Builds(metro, 0.035f, "a metro's ramp");
            Entity e = Entity.Null;
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadTunnel)))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp)) e = all[0];
            CrossSection stands = SegmentCrossSection.Read(Em, e);
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, stands, heavy, TerraformContext.Game).Problem, Is.EqualTo(TunnelSafety.TooSteep));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, heavy, TerraformContext.Game, out _), Is.False);
            Assert.That(RailSections.RailOf(SegmentCrossSection.Read(Em, e)).Kind, Is.EqualTo(RailKind.Metro), "it stays what it is");
            CrossSection single = RoadPresets.Get(RailPresets.DefaultId(RailKind.Metro, 1, Electrification.ThirdRail, RailRules.Current));
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, stands, single, TerraformContext.Game).Problem, Is.Null, "a metro of one track climbs as well");

            // Rules made stricter since take nothing from the kind of railway that runs there.
            float was = RailRules.Current.Kind(RailKind.Metro).MaxGrade;
            RailRules.Current.Kind(RailKind.Metro).MaxGrade = 0.02f;
            try
            {
                TunnelRules.Current.For(TunnelUse.Metro).ShortMaxGrade = 0f;
                Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, stands, single, TerraformContext.Game).Problem, Is.Null);
            }
            finally
            {
                RailRules.Current.Kind(RailKind.Metro).MaxGrade = was;
            }
        }

        [Test]
        public void ATunnelSteeperThanNewRulesAllowStaysAsItWasBuilt()
        {
            CrossSection street = Section("local street");
            Builds(street, 0.069f, "a steep ramp");
            int tunnels = Tunnels();
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadTunnel));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Bezier3 before = Em.GetComponentData<RoadSegment>(all[0]).Curve;

            TunnelRules.Current = new TunnelRules { RoadMaxGrade = 0.03f };
            TunnelRules.Current.For(TunnelUse.Road).ShortMaxGrade = 0f;
            Assert.That(Plan(street, 0.069f).Valid, Is.False, "a new one is refused");
            // A street is built over its deep end.
            Street(RoadPresets.LocalStreet, Deep(street) / 0.069f * 0.5f - 20f);
            Assert.That(Tunnels(), Is.GreaterThanOrEqualTo(tunnels));
            Assert.That(Em.GetComponentData<RoadSegment>(all[0]).Curve, Is.EqualTo(before));
        }
    }
}
