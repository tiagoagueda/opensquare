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
    /// new segment, and the lowest speed restriction holds (#1545).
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
