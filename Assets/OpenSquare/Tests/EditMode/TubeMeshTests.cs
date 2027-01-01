using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The vacuum tube's mesh (#1179): a round tube on each track at its height, the glass
    /// tube's glass on the upper half only, one tube where a track's two lanes pass a joint,
    /// and a domed cap at a dead end. No map is open, so the ground is flat at 0.
    /// </summary>
    public class TubeMeshTests
    {
        const string GlassId = "test.glass-tube";

        [SetUp]
        public void Rules()
        {
            RailRules.Current = RailRules.Default();
            RailPresets.ResetToBuiltIn();
        }

        [TearDown]
        public void Reset() => RailPresets.ResetToBuiltIn();

        static RailCrossSection Tube => RailPresets.Get(RailPresets.DefaultId(RailKind.VacuumTube, 2, Electrification.None, RailRules.Current));

        static CrossSection GlassTube()
        {
            RailCrossSection glass = Tube;
            glass.Id = GlassId;
            glass.Glazed = true;
            Assert.That(RailPresets.Register(glass), Is.Empty);
            return RailSections.FromRail(RailPresets.Get(GlassId));
        }

        static RoadMeshBuilder Segment(CrossSection section, float length = 60f)
        {
            var builder = new RoadMeshBuilder();
            builder.AddSegment(Bezier3.Line(float3.zero, new float3(0f, 0f, length)), length, section);
            return builder;
        }

        /// <summary>The tracks' centre lines across the section, metres right of its middle.</summary>
        static List<float> Tracks(CrossSection section) =>
            Enumerable.Range(0, section.Lanes.Count).Where(k => section.Lanes[k].Type == LaneType.Rail)
                .Select(k => (section.LaneEdges(k).x + section.LaneEdges(k).y) * 0.5f).ToList();

        static IEnumerable<Vector3> Of(RoadMeshBuilder mesh, int subMesh) => mesh.TrianglesOf(subMesh).Select(i => mesh.Vertices[i]);

        /// <summary>How far a point lies from the nearest tube's axis (a line north at the tube's centre height).</summary>
        static float FromAxis(Vector3 p, List<float> tracks)
        {
            float y = TubeProfile.RunningLevelOverLine + TubeProfile.CentreHeight;
            return tracks.Min(x => math.length(new float2(p.x - x, p.y - y)));
        }

        [Test]
        public void EachTrackIsARoundTubeAtItsHeight()
        {
            CrossSection section = RailSections.FromRail(Tube);
            List<float> tracks = Tracks(section);
            Assert.That(tracks.Count, Is.EqualTo(2));
            Assert.That(math.abs(tracks[1] - tracks[0]), Is.EqualTo(TubeProfile.Spacing).Within(0.01f), "the rules' spacing");
            RoadMeshBuilder mesh = Segment(section);
            List<Vector3> skin = Of(mesh, RoadMeshBuilder.RailSubMesh).ToList();
            Assert.That(skin, Is.Not.Empty);
            foreach (Vector3 p in skin)
            {
                Assert.That(FromAxis(p, tracks), Is.EqualTo(TubeProfile.Radius).Within(1e-3f));
            }

            // Above the section's own strips: the collars round the tube.
            List<Vector3> collars = Of(mesh, RoadMeshBuilder.ConcreteSubMesh).Where(p => p.y > 1f).ToList();
            Assert.That(collars.Max(p => FromAxis(p, tracks)), Is.EqualTo(TubeProfile.Radius + TubeProfile.StiffenerDepth).Within(1e-3f), "ring stiffeners stand out");
            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.GlassSubMesh), Is.Empty, "a closed tube has no glass");
            Assert.That(Of(mesh, RoadMeshBuilder.AsphaltSubMesh).Max(p => p.y),
                Is.GreaterThan(TubeProfile.RunningLevelOverLine + TubeProfile.CentreHeight + TubeProfile.Radius), "the seam on the top");
        }

        [Test]
        public void AGlassTubeIsGlassAboveWithItsFloorSeenThrough()
        {
            CrossSection section = GlassTube();
            List<float> tracks = Tracks(section);
            RoadMeshBuilder mesh = Segment(section);
            List<Vector3> glass = Of(mesh, RoadMeshBuilder.GlassSubMesh).ToList();
            Assert.That(glass, Is.Not.Empty);
            float centre = TubeProfile.RunningLevelOverLine + TubeProfile.CentreHeight;
            Assert.That(glass.Min(p => p.y), Is.GreaterThanOrEqualTo(centre - 1e-3f), "glass only on the upper half");
            Assert.That(Of(mesh, RoadMeshBuilder.RailSubMesh).Max(p => p.y), Is.LessThanOrEqualTo(centre + 1e-3f), "the steel below it");
            // The floor at the running level, seen through the glass.
            Assert.That(Of(mesh, RoadMeshBuilder.ConcreteSubMesh).Any(p => math.abs(p.y - TubeProfile.RunningLevelOverLine) < 1e-3f && FromAxis(p, tracks) < TubeProfile.Radius), Is.True);
            Assert.That(Of(mesh, RoadMeshBuilder.ConcreteSubMesh).Max(p => FromAxis(p, tracks)), Is.GreaterThan(TubeProfile.Radius), "the frames carried over the glass");
        }

        [Test]
        public void EveryTrackOfALineHasATubeOfItsOwn()
        {
            foreach (CrossSection section in new[] { RailSections.FromRail(Tube), GlassTube() })
            {
                RoadMeshBuilder mesh = Segment(section);
                List<Vector3> skin = Of(mesh, RoadMeshBuilder.RailSubMesh).ToList();
                List<int> round = Tracks(section).Select(x => skin.Count(p => FromAxis(p, new List<float> { x }) < TubeProfile.Radius + 1e-3f)).ToList();
                Assert.That(round.Count, Is.EqualTo(2));
                Assert.That(round[0], Is.GreaterThan(0), section.Id);
                Assert.That(round[1], Is.EqualTo(round[0]), section.Id + ": the second track's tube");
            }
        }

        [Test]
        public void ATrackDrawnBothWaysThroughAJointIsOneTube()
        {
            var curve = Bezier3.Line(float3.zero, new float3(0f, 0f, 20f));
            var mesh = new RoadMeshBuilder();
            mesh.AddTrackThrough(curve, 1.435f, onBallast: true, crossing: false, deck: false, TrackLook.Tube);
            int once = mesh.Vertices.Count;
            Assert.That(once, Is.GreaterThan(0));
            mesh.AddTrackThrough(curve.Reversed(), 1.435f, onBallast: true, crossing: false, deck: false, TrackLook.Tube);
            Assert.That(mesh.Vertices.Count, Is.EqualTo(once));
            mesh.Clear();
            mesh.AddTrackThrough(curve, 1.435f, onBallast: true, crossing: false, deck: false, TrackLook.Tube);
            Assert.That(mesh.Vertices.Count, Is.EqualTo(once), "a new junction draws it again");
        }

        [Test]
        public void ADeadEndHasADomedCapOnEachTube()
        {
            CrossSection section = RailSections.FromRail(Tube);
            var mesh = new RoadMeshBuilder();
            // The section runs north from its end at the origin; the caps bulge south.
            mesh.AddTubeEnds(float3.zero, new float3(0f, 0f, 1f), section, deck: false);
            List<Vector3> cap = Of(mesh, RoadMeshBuilder.RailSubMesh).ToList();
            Assert.That(cap, Is.Not.Empty);
            Assert.That(cap.Min(p => p.z), Is.EqualTo(-TubeProfile.CapDepth).Within(1e-3f), "out to its tip");
            Assert.That(cap.Max(p => p.z), Is.EqualTo(0f).Within(1e-3f), "from the tube's end");
            List<float> tracks = Tracks(section);
            Assert.That(cap.Count(p => p.z < -TubeProfile.CapDepth + 1e-3f), Is.GreaterThanOrEqualTo(2), "one on each tube");
            Assert.That(cap.Where(p => math.abs(p.z) < 1e-3f).All(p => math.abs(FromAxis(p, tracks) - TubeProfile.Radius) < 1e-3f), Is.True, "its rim on the tube");
        }
    }
}
