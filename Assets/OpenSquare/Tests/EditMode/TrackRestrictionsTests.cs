using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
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
