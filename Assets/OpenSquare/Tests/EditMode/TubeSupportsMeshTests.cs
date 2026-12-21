using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The vacuum tube drawn on pylons, on its plinth, and the track tool starting it 7 m up (#1179). No map: the ground is at 0.</summary>
    public class TubeSupportsMeshTests
    {
        static CrossSection Tube => RoadPresets.Get(RailPresets.DefaultId(RailKind.VacuumTube, 2, Electrification.None, RailRules.Current));

        /// <summary>How many separate structures reach below the ground (pylons' footings), counted along z.</summary>
        static int Footings(RoadMeshBuilder mesh)
        {
            var zs = new List<float>();
            IReadOnlyList<Vector3> vertices = mesh.Vertices;
            foreach (int i in mesh.TrianglesOf(RoadMeshBuilder.PavementSubMesh))
            {
                if (vertices[i].y < -0.4f) zs.Add(vertices[i].z);
            }

            zs.Sort();
            int count = zs.Count > 0 ? 1 : 0;
            for (int k = 1; k < zs.Count; k++)
            {
                if (zs[k] - zs[k - 1] > 5f) count++;
            }

            return count;
        }

        [Test]
        public void OnAViaductTheTubesStandOnPylonsWithNoDeckOrTrackBed()
        {
            Assume.That(Tube, Is.Not.Null);
            var mesh = new RoadMeshBuilder();
            mesh.AddSegment(Bezier3.Line(new float3(0f, 10f, 0f), new float3(0f, 10f, 120f)), 120f, Tube, deck: true);
            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.BallastSubMesh), Is.Empty, "no track bed");
            Assert.That(Footings(mesh), Is.EqualTo(TubeLineParts.PylonCount(120f)), "a pylon about every 27.5 m");
        }

        [Test]
        public void OnTheGroundTheTubesLieOnALowConcretePlinth()
        {
            Assume.That(Tube, Is.Not.Null);
            var mesh = new RoadMeshBuilder();
            mesh.AddSegment(Bezier3.Line(new float3(0f, 0f, 0f), new float3(0f, 0f, 60f)), 60f, Tube);
            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.BallastSubMesh), Is.Empty, "no brown track bed");
            // The tubes' collars are in the concrete sub-mesh too (a paler steel): the plinth is the concrete
            // reaching out past the tubes' skins (and their collars, at most 0.22 m proud of the skin).
            float skin = 0f;
            foreach (int i in mesh.TrianglesOf(RoadMeshBuilder.RailSubMesh)) skin = math.max(skin, math.abs(mesh.Vertices[i].x));
            float top = float.MinValue;
            foreach (int i in mesh.TrianglesOf(RoadMeshBuilder.ConcreteSubMesh))
            {
                if (math.abs(mesh.Vertices[i].x) > skin + 0.3f) top = math.max(top, mesh.Vertices[i].y);
            }

            Assert.That(skin, Is.GreaterThan(0f), "the tubes are drawn");
            Assert.That(top, Is.GreaterThan(RoadMeshBuilder.AsphaltY).And.LessThan(1f), "a low plinth, standing clear of the ground");
            Assert.That(Footings(mesh), Is.EqualTo(0), "no pylons");
        }

        [Test]
        public void OnBridgeSpansThePylonsStandWherePiersWould()
        {
            Assume.That(Tube, Is.Not.Null);
            var path = new BridgePath(new[] { new float3(0f, 10f, 0f), new float3(0f, 10f, 30f), new float3(0f, 10f, 60f), new float3(0f, 10f, 90f) });
            var spans = new List<BridgeSpan> { new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(30f, 60f, BridgeType.Viaduct), new BridgeSpan(60f, 90f, BridgeType.Viaduct) };
            var mesh = new RoadMeshBuilder();
            mesh.AddTubeBridges(path, spans, Tube);
            Assert.That(Footings(mesh), Is.EqualTo(4), "at both ends and between the spans");
        }

        [Test]
        public void TheTrackToolStartsATubeSevenMetresUpAndGivesTheHeightBackAfter()
        {
            Assume.That(Tube, Is.Not.Null);
            CrossSection before = RoadTool.Section;
            RoadVerticalMode mode = RoadTool.Vertical;
            float elevation = RoadTool.Elevation;
            try
            {
                RoadTool.Section = RoadPresets.Get(RoadPresets.LocalStreet);
                RoadTool.SetVertical(RoadVerticalMode.FollowTerrain);
                RoadTool.Elevation = 0f;
                RoadTool.Section = Tube;
                Assert.That(RoadTool.Vertical, Is.EqualTo(RoadVerticalMode.ConstantSlopeElevated));
                Assert.That(RoadTool.Elevation, Is.EqualTo(TubeLineParts.ToolElevation));
                Assert.That(TubeLineParts.ToolElevation, Is.GreaterThanOrEqualTo(RoadEngineering.ViaductFrom), "high enough to be a viaduct");
                RoadTool.Elevation = 0f;   // the player may lower it to the ground
                RoadTool.Section = Tube;
                Assert.That(RoadTool.Elevation, Is.EqualTo(0f), "another tube keeps the player's height");
                RoadTool.Section = RoadPresets.Get(RoadPresets.LocalStreet);
                Assert.That(RoadTool.Vertical, Is.EqualTo(RoadVerticalMode.FollowTerrain), "a street: as before the tube");
                Assert.That(RoadTool.Elevation, Is.EqualTo(0f));
            }
            finally
            {
                RoadTool.Section = before;
                RoadTool.SetVertical(mode);
                RoadTool.Elevation = elevation;
            }
        }
    }
}
