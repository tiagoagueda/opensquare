using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Several pieces of track or street joined into one segment (#1553, <see cref="IslandBuilds.Restore"/>, the one join the
    /// game makes): the drawn platforms and street stops on them stay where they stood, their stretch and side seen from the
    /// new segment, the lowest speed restriction holds (#1545), and the junctions at both ends keep what the player set (#1653).
    /// </summary>
    public class TrackJoinTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("track joins");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        /// <summary>Three pieces from x 0 to 600, 200 m each, the middle one laid from its far end; the segments in order.</summary>
        List<Entity> Pieces(CrossSection section)
        {
            foreach ((float a, float b) in new[] { (0f, 200f), (400f, 200f), (400f, 600f) })
            {
                int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(a, 0f, 0f), new float3(b, 0f, 0f)), section, TerraformContext.ScenarioEditor, out _);
                Assert.That(built, Is.EqualTo(1), $"{a} to {b}: {RoadNetworkEditor.LastRefusal}");
            }

            var pieces = new List<Entity>();
            foreach (float x in new[] { 100f, 300f, 500f }) pieces.Add(RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, 0f), 2f, out _));
            Assert.That(Em.GetComponentData<RoadSegment>(pieces[1]).Curve.A.x, Is.EqualTo(400f).Within(0.01f), "the middle piece runs back");
            return pieces;
        }

        Entity Join(List<Entity> pieces, CrossSection section)
        {
            TerraformResult grading = default;
            RoadGrading.StructureResult structures = default;
            Entity joined = IslandBuilds.Restore(Em, pieces, Bezier3.Line(float3.zero, new float3(600f, 0f, 0f)), section, RoadVerticalMode.FollowTerrain,
                TerraformContext.ScenarioEditor, ref grading, ref structures, out string refusal);
            Assert.That(joined, Is.Not.EqualTo(Entity.Null), refusal);
            foreach (Entity p in pieces) Assert.That(Em.Exists(p), Is.False);
            return joined;
        }

        [Test]
        public void ADrawnPlatformStaysWhereItStoodWhenItsTrackIsJoined()
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 2, Electrification.None, RailRules.Current));
            section.SpeedLimit = 80f / 3.6f;
            List<Entity> pieces = Pieces(section);
            Entity platform = StationEditor.CreatePlatform(Em, pieces[1], 40f, 160f, 1, 6f, PlatformKind.Heavy);
            float3 before = PlatformBuilds.DeckMiddle(Em, platform);
            RoadNetworkEditor.SetTrackRestrictions(Em, new[] { (pieces[1], 40f) });
            for (int i = 0; i < 3; i++) Em.AddComponentData(pieces[i], new RoadBuilt { CalendarMs = 1000L * (i + 1), PaidCents = 500_00, PaidMetres = 200f });

            Entity joined = Join(pieces, section);
            Assert.That(Em.Exists(platform), Is.True, "the platform is still there");
            Platform p = Em.GetComponentData<Platform>(platform);
            Assert.That(p.Segment, Is.EqualTo(joined));
            Assert.That(p.From, Is.EqualTo(240f).Within(0.2f));
            Assert.That(p.To, Is.EqualTo(360f).Within(0.2f));
            Assert.That(p.Side, Is.EqualTo(-1), "its piece ran the other way");
            Assert.That(math.distance(PlatformBuilds.DeckMiddle(Em, platform).xz, before.xz), Is.LessThan(0.2f), "where it stood");
            Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(Em, joined)), Is.EqualTo(40), "no faster than a piece of it was signed");
            RoadBuilt built = Em.GetComponentData<RoadBuilt>(joined);
            Assert.That(built.CalendarMs, Is.EqualTo(1000L), "as old as the oldest piece, so it is not refunded as new track");
            Assert.That(built.PaidFor(Em.GetComponentData<RoadSegment>(joined).Length), Is.EqualTo(1500_00).Within(1), "for what the pieces cost");
        }

        /// <summary>
        /// A street from x 0 to 600 in three pieces of 200 m, with a cross street at each end; the first piece runs back, the
        /// others forward. The settings at the two ends are what is handed on (#1653).
        /// </summary>
        List<Entity> StreetBetweenJunctions(CrossSection section)
        {
            foreach ((float3 a, float3 b) in new[]
            {
                (new float3(200f, 0f, 0f), float3.zero), (new float3(200f, 0f, 0f), new float3(400f, 0f, 0f)), (new float3(400f, 0f, 0f), new float3(600f, 0f, 0f)),
                (new float3(-100f, 0f, 0f), float3.zero), (float3.zero, new float3(0f, 0f, 100f)),
                (new float3(600f, 0f, 0f), new float3(700f, 0f, 0f)), (new float3(600f, 0f, 0f), new float3(600f, 0f, 100f)),
            })
            {
                int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(a, b), section, TerraformContext.ScenarioEditor, out _);
                Assert.That(built, Is.EqualTo(1), $"{a} to {b}: {RoadNetworkEditor.LastRefusal}");
            }

            var pieces = new List<Entity>();
            foreach (float x in new[] { 100f, 300f, 500f }) pieces.Add(RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, 0f), 2f, out _));
            Assert.That(Em.GetComponentData<RoadSegment>(pieces[0]).Curve.A.x, Is.EqualTo(200f).Within(0.01f), "the first piece runs back");
            return pieces;
        }

        static readonly float3 West = float3.zero, East = new float3(600f, 0f, 0f), Middle = new float3(300f, 0f, 0f);

        Entity NodeAt(float3 p)
        {
            Entity node = RoadNetworkEditor.FindNode(Em, p, 0.5f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null), $"a junction at {p}");
            return node;
        }

        /// <summary>
        /// Every kind of setting at an end of the street, for the piece there (<paramref name="into"/> and <paramref name="away"/>:
        /// its lanes to and from the junction) and the roads beyond it.
        /// </summary>
        void SetEverything(float3 at, byte into, byte away)
        {
            Entity node = NodeAt(at);
            Entity road = JunctionEditor.ArmTowards(Em, node, Middle), outer = JunctionEditor.ArmTowards(Em, node, at + (at - Middle)),
                side = JunctionEditor.ArmTowards(Em, node, at + new float3(0f, 0f, 100f));
            Assert.That(JunctionEditor.Set(Em, node, JunctionSettings.Of(IntersectionControl.Signal)), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, node, road, new ArmSettings { OverrideRule = true, Rule = ApproachRule.Stop, Crossing = CrossingRule.Marked, StopBack = 6 }), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, node, side, new ArmSettings { Crossing = CrossingRule.None }), Is.True);
            Assert.That(LaneConnectionEditor.SetRules(Em, node, new[]
            {
                new JunctionLaneRule { FromSegment = road, FromLane = into, ToSegment = side, ToLane = 2, Kind = LaneRuleKind.Connect },
                new JunctionLaneRule { FromSegment = side, FromLane = 1, ToSegment = road, ToLane = away, Kind = LaneRuleKind.Connect },
                new JunctionLaneRule { FromSegment = outer, FromLane = JunctionLaneRule.AnyLane, ToSegment = road, ToLane = JunctionLaneRule.AnyLane, Kind = LaneRuleKind.Disconnect, Vehicles = VehicleMask.Lorry },
            }), Is.True);
            Assert.That(JunctionEditor.SetStages(Em, node, new[] { new JunctionSignalStage { GreenMs = 20_000 }, new JunctionSignalStage { GreenMs = 15_000 } }, new[]
            {
                new JunctionStageMovement { Stage = 0, From = road, To = outer },
                new JunctionStageMovement { Stage = 1, From = side, To = road, Yield = true },
                new JunctionStageMovement { Stage = 1, From = road, To = road, Crossing = true },
            }), Is.True);
        }

        /// <summary>What <see cref="SetEverything"/> set is there for the road now towards the middle, on these lanes of it, and names no road that is gone.</summary>
        void AssertEverything(float3 at, byte into, byte away)
        {
            Entity node = NodeAt(at);
            Entity road = JunctionEditor.ArmTowards(Em, node, Middle), outer = JunctionEditor.ArmTowards(Em, node, at + (at - Middle)),
                side = JunctionEditor.ArmTowards(Em, node, at + new float3(0f, 0f, 100f));
            Assert.That(JunctionEditor.Get(Em, node).Control, Is.EqualTo(IntersectionControl.Signal));
            DynamicBuffer<JunctionArmSetting> arms = Em.GetBuffer<JunctionArmSetting>(node, isReadOnly: true);
            Assert.That(arms.Length, Is.EqualTo(2));
            Assert.That(arms[0].Segment, Is.EqualTo(road));
            Assert.That(arms[0].Arm, Is.EqualTo(new ArmSettings { OverrideRule = true, Rule = ApproachRule.Stop, Crossing = CrossingRule.Marked, StopBack = 6 }));
            Assert.That(arms[1].Segment, Is.EqualTo(side));
            DynamicBuffer<JunctionLaneRule> rules = Em.GetBuffer<JunctionLaneRule>(node, isReadOnly: true);
            Assert.That(rules.Length, Is.EqualTo(3));
            Assert.That((rules[0].FromSegment, rules[0].FromLane, rules[0].ToSegment, rules[0].ToLane), Is.EqualTo((road, into, side, (byte)2)));
            Assert.That((rules[1].FromSegment, rules[1].FromLane, rules[1].ToSegment, rules[1].ToLane), Is.EqualTo((side, (byte)1, road, away)));
            Assert.That((rules[2].FromSegment, rules[2].ToSegment, rules[2].Vehicles), Is.EqualTo((outer, road, VehicleMask.Lorry)));
            Assert.That(Em.GetBuffer<JunctionSignalStage>(node, isReadOnly: true).Length, Is.EqualTo(2));
            DynamicBuffer<JunctionStageMovement> movements = Em.GetBuffer<JunctionStageMovement>(node, isReadOnly: true);
            Assert.That(movements.Length, Is.EqualTo(3));
            Assert.That((movements[0].From, movements[0].To), Is.EqualTo((road, outer)));
            Assert.That((movements[1].From, movements[1].To, movements[1].Yield), Is.EqualTo((side, road, true)));
            Assert.That((movements[2].From, movements[2].To, movements[2].Crossing), Is.EqualTo((road, road, true)));
        }

        [Test]
        public void TheJunctionsAtBothEndsKeepTheirSettingsWhenTheTrackBetweenIsJoined()
        {
            // A local street's lanes: pavement, back, forward, pavement. The first piece runs back, so its forward lane comes
            // in at the west junction; the joined road runs forward, where its backward lane does.
            CrossSection section = RoadNetworkEditor.DefaultCrossSection();
            Assert.That((section.Lanes.Count, section.Lanes[1].Direction, section.Lanes[2].Direction), Is.EqualTo((4, LaneDirection.Backward, LaneDirection.Forward)));
            List<Entity> pieces = StreetBetweenJunctions(section);
            SetEverything(West, into: 2, away: 1);
            SetEverything(East, into: 2, away: 1);
            uint version = RoadNetworkEditor.GetVersion(Em);

            Entity joined = Join(pieces, section);
            Assert.That(Em.GetComponentData<RoadSegment>(joined).Start, Is.EqualTo(NodeAt(West)), "it runs forward");
            AssertEverything(West, into: 1, away: 2);
            AssertEverything(East, into: 2, away: 1);
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.GreaterThan(version));
        }

        [Test]
        public void TheSettingsStayWhenTheTrackCannotBeJoined()
        {
            CrossSection section = RoadNetworkEditor.DefaultCrossSection();
            List<Entity> pieces = StreetBetweenJunctions(section);
            SetEverything(West, into: 2, away: 1);
            SetEverything(East, into: 2, away: 1);
            // Between two of the pieces too: that junction goes with them, and is made again.
            Entity between = NodeAt(new float3(200f, 0f, 0f));
            Assert.That(JunctionEditor.Set(Em, between, JunctionSettings.Of(IntersectionControl.Signal)), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, between, pieces[1], new ArmSettings { Crossing = CrossingRule.Marked }), Is.True);

            // A line shorter than a road may be is refused, and the pieces are laid again as they were.
            TerraformResult grading = default;
            RoadGrading.StructureResult structures = default;
            Entity joined = IslandBuilds.Restore(Em, pieces, Bezier3.Line(float3.zero, new float3(2f, 0f, 0f)), section, RoadVerticalMode.FollowTerrain,
                TerraformContext.ScenarioEditor, ref grading, ref structures, out string refusal);
            Assert.That(joined, Is.EqualTo(Entity.Null));
            Assert.That(refusal, Is.Not.Null);
            foreach (Entity p in pieces) Assert.That(Em.Exists(p), Is.False, "they are new roads");

            AssertEverything(West, into: 2, away: 1);
            AssertEverything(East, into: 2, away: 1);
            Entity again = NodeAt(new float3(200f, 0f, 0f));
            Assert.That(again, Is.Not.EqualTo(between));
            Assert.That(JunctionEditor.Get(Em, again).Control, Is.EqualTo(IntersectionControl.Signal));
            Entity second = RoadNetworkEditor.FindSegment(Em, Middle, 2f, out _);
            Assert.That(JunctionEditor.GetArm(Em, again, second).Crossing, Is.EqualTo(CrossingRule.Marked));
            Assert.That(Em.GetBuffer<JunctionArmSetting>(again, isReadOnly: true).Length, Is.EqualTo(1));
        }

        [Test]
        public void ADrawnStreetStopStaysWhereItStoodWhenItsStreetIsJoined()
        {
            CrossSection section = RoadNetworkEditor.DefaultCrossSection();
            List<Entity> pieces = Pieces(section);
            const float RightPavement = 4.75f;
            var draw = new DrawStreetStopCommand(new float3(300f, 0f, 0f), 90f, 114f, RightPavement, StreetStopServes.Buses, shelter: true, editor: true);
            draw.Apply(Em, 0);
            Assert.That(draw.Stop, Is.Not.EqualTo(Entity.Null), draw.Reason);
            StreetStop before = Em.GetComponentData<StreetStop>(draw.Stop);
            TransportFacility pole = Em.GetComponentData<TransportFacility>(draw.Stop);

            Entity joined = Join(pieces, section);
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, draw.Stop), Is.True, "still a drawn stop");
            StreetStop s = Em.GetComponentData<StreetStop>(draw.Stop);
            Assert.That(s.Segment, Is.EqualTo(joined));
            Assert.That(s.From, Is.EqualTo(400f - before.To).Within(0.2f));
            Assert.That(s.To, Is.EqualTo(400f - before.From).Within(0.2f));
            Assert.That(s.Side, Is.EqualTo(-before.Side), "its piece ran the other way");
            Assert.That(s.Runs, Is.EqualTo(-before.Runs));
            Assert.That(s.Across, Is.EqualTo(-before.Across).Within(0.01f));
            Assert.That(s.Strip, Is.EqualTo(section.Lanes.Count - 1 - before.Strip));
            Assert.That(s.Berths, Is.EqualTo(before.Berths));
            TransportFacility now = Em.GetComponentData<TransportFacility>(draw.Stop);
            Assert.That(math.distance(now.Position.xz, pole.Position.xz), Is.LessThan(0.05f), "its pole where it stood");
            Assert.That(math.cos(now.Yaw - pole.Yaw), Is.GreaterThan(0.999f), "facing as it did");
        }
    }
}
