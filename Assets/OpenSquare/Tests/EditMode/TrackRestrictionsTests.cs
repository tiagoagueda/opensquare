using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Scripting;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A speed restriction on a stretch of railway (#1002): every track signed at
    /// its own limit below the line speed, which stays as built, valid as any lane
    /// limit, and lifted again; roads are left alone.
    /// </summary>
    public class TrackRestrictionsTests
    {
        static CrossSection Railway() => RailSections.FromRail(RailPresets.Get(RailPresets.Default));

        // The railways are the town's, whatever ruleset an earlier test or the
        // editor left loaded: a brush leaves the state's alone (#1002). Both ways
        // a railway's owner is looked up are the town's: by its kind (the rail
        // rules) and, for a section no preset knows, by its road class.
        [SetUp]
        public void SetUp()
        {
            Rules.Clear();
            NationalAssets.Reset();
            RailRules rail = RailRules.Default();
            foreach (RailKind kind in System.Enum.GetValues(typeof(RailKind))) rail.SetOwner(kind, TransportOwner.Municipal);
            RailRules.Current = rail;
            RoadCostRules roads = RoadCostRules.Default();
            for (int i = 0; i < roads.Owners.Length; i++) roads.Owners[i] = TransportOwner.Municipal;
            RoadCostRules.Current = roads;
        }

        [TearDown]
        public void TearDown()
        {
            Rules.Clear();
            NationalAssets.Reset();
        }

        /// <summary>Who owns a railway as the brush sees it, and why, for a failure's message.</summary>
        static string OwnerOf(CrossSection section) =>
            $"owner {RoadCosts.OwnerOf(section)}, preset {(RailSections.RailOf(section) is RailCrossSection r ? r.Kind.ToString() : "none")}, class {section?.Class}, changer {RailSections.IsGaugeChanger(section)}";

        [Test]
        public void ARestrictionSignsEveryTrackBelowTheLineSpeed()
        {
            CrossSection rail = Railway();
            float line = TrackRestrictions.LineKmh(rail);
            Assert.That(line, Is.GreaterThan(60f));
            Assert.That(TrackRestrictions.Of(rail), Is.Zero, "as built");

            int asked = 60;
            CrossSection slow = TrackRestrictions.With(rail, asked);
            Assert.That(TrackRestrictions.Of(slow), Is.EqualTo(asked));
            Assert.That(slow.SpeedLimit, Is.EqualTo(rail.SpeedLimit), "the line speed stays, so the switches keep their size");
            Assert.That(rail.Lanes.All(l => l.SpeedLimit == 0f), Is.True, "the section itself is not changed");
            for (int i = 0; i < slow.Lanes.Count; i++)
            {
                if (slow.Lanes[i].Type == LaneType.Rail) Assert.That(slow.LaneSpeedLimit(i) * 3.6f, Is.EqualTo(asked).Within(0.01f), $"track {i}");
                else Assert.That(slow.Lanes[i].SpeedLimit, Is.Zero, $"strip {i}");
            }

            Assert.That(slow.Validate(), Is.Empty, "a valid section, saved as any lane limit");

            CrossSection lifted = TrackRestrictions.With(slow, 0);
            Assert.That(TrackRestrictions.Of(lifted), Is.Zero);
            Assert.That(lifted.Lanes.All(l => l.SpeedLimit == 0f), Is.True);
            Assert.That(TrackRestrictions.Of(TrackRestrictions.With(rail, (int)line + 10)), Is.Zero, "never above the line speed");
            Assert.That(TrackRestrictions.Of(TrackRestrictions.With(rail, 65)), Is.EqualTo(60), "in whole steps");
        }

        [Test]
        public void TheCommandSignsTheRailwayNearestAndSaysWhyWhenItCannot()
        {
            using var world = new World("track restriction");
            EntityManager em = world.EntityManager;
            Entity clock = em.CreateEntity(typeof(SimClock));
            em.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            var curve = Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, 0f, 0f));
            Assert.That(RoadNetworkEditor.BuildRoad(em, curve, Railway(), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));

            var at = new float3(200f, 0f, 1f);
            var slow = new SetTrackRestrictionCommand(at, 60);
            Assert.That(slow.Validate(), Is.Null);
            slow.Apply(em, 1);
            Assert.That(slow.Reason, Is.Null);
            Assert.That(slow.Applied, Is.EqualTo(60));
            Entity segment = RoadNetworkEditor.FindSegment(em, at, RoadSpec.SnapRadius, out _);
            Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(em, segment)), Is.EqualTo(60));

            var again = new SetTrackRestrictionCommand(at, 60);
            again.Apply(em, 2);
            Assert.That(again.Applied, Is.EqualTo(-1));
            Assert.That(again.Reason, Is.Not.Null, "nothing to change says so");

            var lift = new SetTrackRestrictionCommand(at, 0);
            lift.Apply(em, 3);
            Assert.That(lift.Applied, Is.Zero);
            Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(em, segment)), Is.Zero);

            var nowhere = new SetTrackRestrictionCommand(new float3(2000f, 0f, 2000f), 60);
            nowhere.Apply(em, 4);
            Assert.That(nowhere.Reason, Is.EqualTo("There is no railway there."));

            // A peer's hostile copy: out of range is refused before it applies, and the constructor keeps to the range.
            Assert.That(new SetTrackRestrictionCommand(at, -50).Kmh, Is.Zero);
            Assert.That(new SetTrackRestrictionCommand(at, int.MaxValue).Kmh, Is.EqualTo(RailSpeedLimits.MaxTopSpeedKmh));
            Assert.That(new SetTrackRestrictionCommand(new float3(float.NaN, 0f, 0f), 60).Validate(), Is.Not.Null);
            Assert.That(new SetLineTopSpeedCommand(1, -10).Kmh, Is.Zero);
        }

        static EntityManager WorldWithClock(World world)
        {
            EntityManager em = world.EntityManager;
            Entity clock = em.CreateEntity(typeof(SimClock));
            em.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            return em;
        }

        [Test]
        public void TheBrushSignsEveryRailwayItTakesAndNoRoad()
        {
            using var world = new World("track restriction brush");
            EntityManager em = WorldWithClock(world);
            Assert.That(RoadNetworkEditor.BuildRoad(em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, 0f, 0f)), Railway(), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Assert.That(RoadNetworkEditor.BuildRoad(em, Bezier3.Line(new float3(0f, 0f, 40f), new float3(400f, 0f, 40f)), Railway(), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            CrossSection road = RoadPresets.BuiltIn().First(s => s.Network == TrackNetwork.Road);
            Assert.That(RoadNetworkEditor.BuildRoad(em, Bezier3.Line(new float3(0f, 0f, -30f), new float3(400f, 0f, -30f)), road, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));

            var brush = new SetTrackRestrictionCommand(new float3(200f, 0f, 20f), 80, 60f);
            Assert.That(brush.Validate(), Is.Null);
            brush.Apply(em, 1);
            Assert.That(brush.Reason, Is.Null, OwnerOf(Railway()));
            Assert.That(brush.Changed, Is.EqualTo(2), "both railways, not the road");
            foreach (float z in new[] { 0f, 40f })
            {
                Entity segment = RoadNetworkEditor.FindSegment(em, new float3(200f, 0f, z), RoadSpec.SnapRadius, out _, TrackNetwork.Rail);
                Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(em, segment)), Is.EqualTo(80), $"the railway at z {z}");
            }

            Entity street = RoadNetworkEditor.FindSegment(em, new float3(200f, 0f, -30f), RoadSpec.SnapRadius, out _, TrackNetwork.Road);
            Assert.That(SegmentCrossSection.Read(em, street).Lanes.All(l => l.SpeedLimit == 0f), Is.True, "the road keeps its limits");

            var again = new SetTrackRestrictionCommand(new float3(200f, 0f, 20f), 80, 60f);
            again.Apply(em, 2);
            Assert.That(again.Changed, Is.Zero);
            Assert.That(again.Reason, Is.EqualTo("The track is already restricted to that speed."));

            var lift = new SetTrackRestrictionCommand(new float3(200f, 0f, 20f), 0, 60f);
            lift.Apply(em, 3);
            Assert.That(lift.Changed, Is.EqualTo(2));
            var bare = new SetTrackRestrictionCommand(new float3(200f, 0f, 20f), 0, 60f);
            bare.Apply(em, 4);
            Assert.That(bare.Reason, Is.EqualTo("The track already runs at its line speed: a restriction is below it."));

            var nowhere = new SetTrackRestrictionCommand(new float3(2000f, 0f, 2000f), 80, 60f);
            nowhere.Apply(em, 5);
            Assert.That(nowhere.Reason, Is.EqualTo("There is no railway there."));

            // A peer's hostile brush: too wide is cut down, a NaN refused.
            Assert.That(new SetTrackRestrictionCommand(float3.zero, 80, 1e9f).Radius, Is.EqualTo(SpeedZones.MaxRadius));
            Assert.That(new SetTrackRestrictionCommand(float3.zero, 80, -5f).Radius, Is.Zero);
            Assert.That(new SetTrackRestrictionCommand(float3.zero, 80, float.NaN).Radius, Is.Zero, "a NaN brush is the nearest stretch");
            Assert.That(new SetTrackRestrictionCommand(float3.zero, 0, 0f, int.MaxValue).Mph, Is.EqualTo(RailSpeedLimits.MaxTopSpeedKmh));
        }

        [Test]
        public void InMphARestrictionIsSignedOnAFiveMphStep()
        {
            using var world = new World("track restriction mph");
            EntityManager em = WorldWithClock(world);
            Assert.That(RoadNetworkEditor.BuildRoad(em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, 0f, 0f)), Railway(), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            var at = new float3(200f, 0f, 1f);
            double mph = Core.Setup.DisplayUnits.KilometresPerHourPerMph;
            var slow = SetTrackRestrictionCommand.InUnits(at, (float)(45 * mph), Core.Setup.UnitSystem.Imperial);
            Assert.That(slow.Mph, Is.EqualTo(45));
            Assert.That(slow.Kmh, Is.Zero);
            slow.Apply(em, 1);
            Assert.That(slow.Reason, Is.Null);
            Entity segment = RoadNetworkEditor.FindSegment(em, at, RoadSpec.SnapRadius, out _);
            float signed = TrackRestrictions.OfKmh(SegmentCrossSection.Read(em, segment));
            Assert.That(signed, Is.EqualTo((float)(45 * mph)).Within(0.01f), "45 mph, not 72 or 70 km/h");
            Assert.That(RailSpeedLimits.Shown(signed, Core.Setup.UnitSystem.Imperial), Is.EqualTo(45.0).Within(0.01));
            Assert.That(SetTrackRestrictionCommand.InUnits(at, 70f, Core.Setup.UnitSystem.Metric).Kmh, Is.EqualTo(70));
            Assert.That(SetLineTopSpeedCommand.InUnits(1, (float)(50 * mph), Core.Setup.UnitSystem.Imperial).Mph, Is.EqualTo(50));
        }

        [Test]
        public void ARestrictionHasABoardAtEachEnd()
        {
            // 120 km/h track, 60 km/h restricted after the node: a 60 board into it, a 120 board out of it at its far end.
            Assert.That(TrackRestrictions.NeedsBoard(60f, true, new[] { 120f }), Is.True, "where it starts");
            Assert.That(TrackRestrictions.NeedsBoard(120f, true, new[] { 60f }), Is.True, "where it ends: the line speed again");
            Assert.That(TrackRestrictions.NeedsBoard(60f, true, new[] { 60.2f }), Is.False, "the same restriction on: no board between");
            Assert.That(TrackRestrictions.NeedsBoard(120f, false, new[] { 160f }), Is.False, "no restriction there: line speeds change unsigned, as before");
            Assert.That(TrackRestrictions.NeedsBoard(60f, true, new float[0]), Is.False, "a track's end");
            Assert.That(TrackRestrictions.NeedsBoard(120f, true, new[] { 60f, 120f }), Is.False, "a junction where the main line runs on at its speed");

            CrossSection rail = Railway();
            CrossSection slow = TrackRestrictions.With(rail, 60);
            Assert.That(TrackRestrictions.EffectiveKmh(slow), Is.EqualTo(60f).Within(0.01f));
            Assert.That(TrackRestrictions.EffectiveKmh(rail), Is.EqualTo(TrackRestrictions.LineKmh(rail)));
        }

        [Test]
        public void RoadsAreNoTrack()
        {
            CrossSection road = RoadPresets.BuiltIn().First(s => s.Network == TrackNetwork.Road);
            Assert.That(TrackRestrictions.With(road, 30), Is.SameAs(road));
            Assert.That(TrackRestrictions.Of(road), Is.Zero);
            Assert.That(TrackRestrictions.LineKmh(road), Is.Zero);
            Assert.That(TrackRestrictions.Of(null), Is.Zero);
        }
    }
}
