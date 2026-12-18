using System.Collections.Generic;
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
    /// A maglev's guideway as the road meshes draw it (issue #1178): in the
    /// air, its beams on their own piers with no deck or track bed under
    /// them; on the ground, the beam on the formation. No map is open, so the
    /// ground is flat at 0.
    /// </summary>
    public class MaglevGuidewayMeshTests
    {
        static CrossSection Maglev()
        {
            CrossSection section = RoadPresets.Get(RailPresets.DefaultId(RailKind.Maglev, 2, Electrification.None, RailRules.Current));
            Assume.That(section, Is.Not.Null);
            return section;
        }

        static void Heights(RoadMeshBuilder mesh, int subMesh, out float low, out float high)
        {
            IReadOnlyList<Vector3> v = mesh.Vertices;
            low = float.MaxValue;
            high = float.MinValue;
            foreach (int i in mesh.TrianglesOf(subMesh))
            {
                low = math.min(low, v[i].y);
                high = math.max(high, v[i].y);
            }
        }

        [Test]
        public void InTheAirItIsTwoBeamsOnSinglePiersWithNoDeck()
        {
            const float height = 10f, length = 100f;
            var mesh = new RoadMeshBuilder();
            mesh.AddSegment(Bezier3.Line(new float3(0f, height, 0f), new float3(0f, height, length)), length, Maglev(), deck: true);

            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.BallastSubMesh).Count, Is.EqualTo(0), "no track bed");
            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.ConcreteSubMesh).Count, Is.GreaterThan(0), "the beams");
            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.RailSubMesh).Count, Is.GreaterThan(0), "stators, guidance rails and joints");

            // The running surface where it was; the beams' undersides 1.8 m below it.
            Heights(mesh, RoadMeshBuilder.ConcreteSubMesh, out float low, out float high);
            float running = height + RoadMeshBuilder.AsphaltY + MaglevGuideway.RunningHeight;
            Assert.That(high, Is.EqualTo(running).Within(0.01f));
            Assert.That(low, Is.EqualTo(running - MaglevGuideway.BeamDepth).Within(0.01f));

            // Piers from just below the ground up to the beams, one for both beams every span: four over 100 m.
            Heights(mesh, RoadMeshBuilder.PavementSubMesh, out float foot, out float head);
            Assert.That(foot, Is.EqualTo(-0.5f).Within(0.01f));
            Assert.That(head, Is.EqualTo(running - MaglevGuideway.BeamDepth).Within(0.01f));
            var columns = new HashSet<int>();
            IReadOnlyList<Vector3> v = mesh.Vertices;
            foreach (int i in mesh.TrianglesOf(RoadMeshBuilder.PavementSubMesh))
            {
                if (v[i].y < 1f) columns.Add(Mathf.FloorToInt(v[i].z / 25f));
            }

            Assert.That(columns.Count, Is.EqualTo(MaglevGuideway.PierCount(length)));

            // Nothing as wide as a deck: everything within the beams and the crossheads.
            float reach = 0f;
            foreach (Vector3 p in v) reach = math.max(reach, math.abs(p.x));
            Assert.That(reach, Is.LessThan(Maglev().HalfWidth));
        }

        [Test]
        public void OnTheGroundTheBeamStandsOnTheFormation()
        {
            const float length = 60f;
            var mesh = new RoadMeshBuilder();
            mesh.AddSegment(Bezier3.Line(float3.zero, new float3(0f, 0f, length)), length, Maglev(), deck: false);
            Heights(mesh, RoadMeshBuilder.ConcreteSubMesh, out float low, out float high);
            Assert.That(high, Is.EqualTo(RoadMeshBuilder.AsphaltY + MaglevGuideway.RunningHeight).Within(0.01f));
            Assert.That(low, Is.LessThanOrEqualTo(RoadMeshBuilder.AsphaltY + 0.01f), "down to the formation");
        }

        [Test]
        public void ACurveBanksTheBeamInward()
        {
            // A quarter circle of about 400 m turning right (from +Z toward +X).
            const float r = 400f;
            float k = 0.5523f * r;
            var curve = new Bezier3(new float3(0f, 10f, 0f), new float3(0f, 10f, k), new float3(r - k, 10f, r), new float3(r, 10f, r));
            float length = curve.Length();
            var mesh = new RoadMeshBuilder();
            mesh.AddSegment(curve, length, Maglev(), deck: true, piers: false);

            // The beam's top is no longer level across: its inner (right) edge is lower than its outer.
            Heights(mesh, RoadMeshBuilder.ConcreteSubMesh, out float _, out float high);
            float running = 10f + RoadMeshBuilder.AsphaltY + MaglevGuideway.RunningHeight;
            Assert.That(high, Is.GreaterThan(running + 0.2f), "the outer edge raised");
        }

        [Test]
        public void OnlyMaglevTrackIsDrawnAsAGuideway()
        {
            RailRules rules = RailRules.Current;
            CrossSection maglev = RoadPresets.Get(RailPresets.DefaultId(RailKind.Maglev, 2, Electrification.None, rules));
            Assert.That(maglev, Is.Not.Null);
            Assert.That(RoadMeshBuilder.IsMaglevGuideway(maglev), Is.True);
            Assert.That(RoadMeshBuilder.IsMaglevGuideway(RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, rules))), Is.False);
            Assert.That(RoadMeshBuilder.IsMaglevGuideway(RoadPresets.Get(RoadPresets.LocalStreet)), Is.False);
            Assert.That(RoadMeshBuilder.IsMaglevGuideway(null), Is.False);

            // The default elevation is in the usual range, and the speed the curves bank for is the kind's design speed.
            Assert.That(MaglevGuideway.DefaultElevation, Is.GreaterThanOrEqualTo(MaglevGuideway.UsualLowest).And.LessThanOrEqualTo(MaglevGuideway.UsualHighest));
            Assert.That(rules.Kind(RailKind.Maglev).DesignSpeed, Is.GreaterThan(100f));
        }
    }
}
