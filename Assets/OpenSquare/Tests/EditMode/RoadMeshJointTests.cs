using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The road meshes at nodes (#1125, #1130, #1141): a bend of a divided road
    /// keeps its median through the node, a level crossing carries the road's
    /// pavements over the track, and a road in a fork is pushed off its partner.
    /// No map is open, so the ground is flat at 0.
    /// </summary>
    public class RoadMeshJointTests
    {
        static float3 Dir(float degrees)
        {
            float r = math.radians(degrees);
            return new float3(math.cos(r), 0f, math.sin(r));
        }

        /// <summary>An arm as RoadMeshPresenter makes it: the segment starts at the node (or ends there), cut back by trim.</summary>
        static RoadMeshBuilder.JunctionArm Arm(CrossSection section, float degrees, float trim, bool atStart)
        {
            float2 carriageway = section.CarriagewayEdges();
            return new RoadMeshBuilder.JunctionArm
            {
                End = Dir(degrees) * trim,
                Direction = Dir(degrees),
                Carriageway = atStart ? carriageway : -carriageway.yx,
                Outer = new float2(-section.HalfWidth, section.HalfWidth),
                Track = section.Network != TrackNetwork.Road,
                Surface = RoadMeshBuilder.CarriagewaySurface(section),
                Section = atStart ? section : section.Reversed(),
            };
        }

        /// <summary>The builder after drawing: its vertices and triangles are read as built, with no Unity mesh, so these run outside Unity too.</summary>
        static RoadMeshBuilder Build(System.Action<RoadMeshBuilder> draw)
        {
            var builder = new RoadMeshBuilder();
            draw(builder);
            return builder;
        }

        static int CountNear(RoadMeshBuilder mesh, int subMesh, float3 at, float radius)
        {
            IReadOnlyList<Vector3> vertices = mesh.Vertices;
            int count = 0;
            foreach (int i in mesh.TrianglesOf(subMesh))
            {
                if (math.distance(((float3)vertices[i]).xz, at.xz) <= radius) count++;
            }

            return count;
        }

        /// <summary>Whether a triangle of the submesh covers the point, seen from above (edges included).</summary>
        static bool Covers(RoadMeshBuilder mesh, int subMesh, float3 at) => Covers(mesh, subMesh, at.xz);

        static float Cross(float2 u, float2 v) => u.x * v.y - u.y * v.x;

        [Test]
        public void AMotorwayBentAtANodeKeepsItsMedianThroughIt()
        {
            CrossSection motorway = RoadPresets.Get(RoadPresets.Motorway);
            Assume.That(motorway.Has(LaneType.Median), "the motorway has a median");
            RoadMeshBuilder mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(motorway, 180f, 3f, atStart: false),
                Arm(motorway, 10f, 3f, atStart: true),
            }));

            // The median is pavement (raised) and runs over the node itself: no opening of plain asphalt.
            float2 median = default;
            for (int k = 0; k < motorway.Lanes.Count; k++)
            {
                if (motorway.Lanes[k].Type == LaneType.Median) median = motorway.LaneEdges(k);
            }

            // Probed a metre out along each arm, inside the node's trim, where only the joint draws: the
            // median's corners lie on its edges, 1.5 m out (a little more at the mitre), never near its middle.
            float middle = (median.x + median.y) * 0.5f;
            float3 outOnMedian = Dir(10f) + Bezier3.RightOf(Dir(10f)) * middle;
            float3 inOnMedian = Dir(180f) - Bezier3.RightOf(Dir(180f)) * middle;
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, outOnMedian), Is.True, "the median runs on beyond the node");
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, inOnMedian), Is.True, "the median comes in to the node");
            Assert.That(Covers(mesh, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(motorway)), outOnMedian), Is.False, "no plate under the median");

            // A fast road's dashes are 18 m apart, so a joint has one from half of that on (StripJoints.Dashes, #1406); here it is 12 m long.
            mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(motorway, 180f, 6f, atStart: false),
                Arm(motorway, 10f, 6f, atStart: true),
            }));
            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.MarkingSubMesh).Count, Is.GreaterThan(0), "lane lines run on through the bend");
        }

        [Test]
        public void ALevelCrossingCarriesThePavementsOverTheTrack()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            CrossSection track = RoadPresets.Get(RoadPresets.TramTrack);
            Assume.That(street.Has(LaneType.Sidewalk) && track.Network == TrackNetwork.Tram);
            float roadTrim = track.HalfWidth + 0.5f, trackTrim = street.HalfWidth + 0.5f;
            RoadMeshBuilder mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(street, 0f, roadTrim, atStart: true),
                Arm(street, 180f, roadTrim, atStart: false),
                Arm(track, 90f, trackTrim, atStart: true),
                Arm(track, 270f, trackTrim, atStart: false),
            }));

            // Over the track the pavements come down, in concrete; either side of it they stand raised; the track's bed is under the node.
            float3 sidewalk = new float3(0f, 0f, street.HalfWidth - 1f);
            Assert.That(CountNear(mesh, RoadMeshBuilder.ConcreteSubMesh, sidewalk, 1.5f), Is.GreaterThan(0));
            Assert.That(CountNear(mesh, RoadMeshBuilder.PavementSubMesh, sidewalk + new float3(roadTrim, 0f, 0f), 1.5f), Is.GreaterThan(0));
            Assert.That(mesh.TrianglesOf(RoadMeshBuilder.BallastSubMesh).Count, Is.GreaterThan(0));
        }

        [Test]
        public void TwoUnlikeRoadsKeepTheirPlate()
        {
            CrossSection motorway = RoadPresets.Get(RoadPresets.Motorway);
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            RoadMeshBuilder mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(motorway, 180f, 3f, atStart: false),
                Arm(street, 0f, 3f, atStart: true),
            }));

            // The plate's fan meets at the node.
            Assert.That(CountNear(mesh, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(street)), float3.zero, 0.01f), Is.GreaterThan(0));
        }

        // ---------- junction corners (#1126, #1127, #1128, #1131), read from the builder: no Unity mesh needed ----------

        /// <summary>A junction of arms 120 m long leaving the node at these angles, each cut back as the road editor cuts it.</summary>
        static RoadMeshBuilder Junction(params (CrossSection section, float degrees)[] arms)
        {
            var nodeArms = new List<RoadGeometry.NodeArm>();
            foreach ((CrossSection section, float degrees) in arms)
            {
                nodeArms.Add(new RoadGeometry.NodeArm { Direction = Dir(degrees), SegmentLength = 120f, HalfWidth = section.HalfWidth });
            }

            var trims = new float[arms.Length];
            RoadGeometry.ComputeTrims(nodeArms, trims);
            var junctionArms = new List<RoadMeshBuilder.JunctionArm>();
            for (int i = 0; i < arms.Length; i++)
            {
                RoadMeshBuilder.JunctionArm arm = Arm(arms[i].section, arms[i].degrees, trims[i], atStart: true);
                // As the presenter gives a path with no carriageway: all pavement.
                if (math.all(arm.Carriageway == float2.zero)) arm.Carriageway = new float2(-0.01f, 0.01f);
                junctionArms.Add(arm);
            }

            var builder = new RoadMeshBuilder();
            builder.AddJunction(float3.zero, junctionArms);
            return builder;
        }

        /// <summary>Whether a triangle of the builder's submesh covers the point, seen from above.</summary>
        static bool Covers(RoadMeshBuilder builder, int subMesh, float2 p)
        {
            IReadOnlyList<Vector3> vertices = builder.Vertices;
            IReadOnlyList<int> triangles = builder.TrianglesOf(subMesh);
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                float2 a = ((float3)vertices[triangles[i]]).xz, b = ((float3)vertices[triangles[i + 1]]).xz, c = ((float3)vertices[triangles[i + 2]]).xz;
                float ab = Cross(b - a, p - a), bc = Cross(c - b, p - b), ca = Cross(a - c, p - c);
                const float e = 1e-4f;
                if (math.abs(Cross(b - a, c - a)) < 1e-6f) continue; // a kerb's wall, edge on from above
                if ((ab >= -e && bc >= -e && ca >= -e) || (ab <= e && bc <= e && ca <= e)) return true;
            }

            return false;
        }

        static float2 At(float degrees, float distance) => Dir(degrees).xz * distance;

        [Test]
        public void ASharpBendIsAHairpinWithAGoreNotAnArrowheadOfAsphalt()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            float2 carriageway = street.CarriagewayEdges();
            float kerb = carriageway.y, back = street.HalfWidth;
            Assume.That(back - kerb, Is.GreaterThan(1f), "the local street has pavements");
            RoadMeshBuilder b = Junction((street, 0f), (street, 40f));
            int asphalt = RoadMeshBuilder.AsphaltSubMesh, pavement = RoadMeshBuilder.PavementSubMesh;

            // Between the two roads, past where their kerbs meet: a gore of pavement, not road.
            float nose = kerb / math.sin(math.radians(20f));
            float2 gore = At(20f, nose + 1.5f);
            Assert.That(Covers(b, asphalt, gore), Is.False, "no asphalt in the gore");
            Assert.That(Covers(b, pavement, gore), Is.True, "the gore is pavement");

            // Round the back of the node, the carriageway, then its pavement, then nothing: no point of asphalt beyond.
            Assert.That(Covers(b, asphalt, At(180f, kerb - 0.5f)), Is.True, "the turn's carriageway reaches round the node");
            Assert.That(Covers(b, pavement, At(180f, (kerb + back) * 0.5f)), Is.True, "the pavement runs round the outside");
            Assert.That(Covers(b, asphalt, At(180f, back + 0.5f)) || Covers(b, pavement, At(180f, back + 0.5f)), Is.False, "nothing beyond the pavement");
        }

        [Test]
        public void TheInnerCornerOfABendOfUnlikeRoadsHasNoGrass()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet), collector = RoadPresets.Get(RoadPresets.Collector);
            Assume.That(collector.HalfWidth, Is.GreaterThan(street.HalfWidth));
            RoadMeshBuilder b = Junction((street, 0f), (collector, 90f));

            // Every point of the inner corner, inside either road and short of where both are cut back, is drawn.
            float trimStreet = collector.HalfWidth, trimCollector = street.HalfWidth;
            for (float x = 0.25f; x < trimStreet; x += 0.5f)
            {
                for (float z = 0.25f; z < trimCollector; z += 0.5f)
                {
                    var p = new float2(x, z);
                    Assert.That(Covers(b, RoadMeshBuilder.AsphaltSubMesh, p) || Covers(b, RoadMeshBuilder.PavementSubMesh, p), Is.True, $"grass at {p}");
                }
            }
        }

        [Test]
        public void AWideGapKeepsTheJunctionInsideItsPavement()
        {
            // Three streets 45 degrees apart: 270 degrees between the outer two (#1131's spike).
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            float kerb = street.CarriagewayEdges().y, back = street.HalfWidth;
            RoadMeshBuilder b = Junction((street, 0f), (street, 45f), (street, 90f));
            Assert.That(Covers(b, RoadMeshBuilder.AsphaltSubMesh, At(225f, kerb * 0.5f)), Is.True, "the junction behind the node");
            Assert.That(Covers(b, RoadMeshBuilder.PavementSubMesh, At(225f, (kerb + back) * 0.5f + 0.5f)), Is.True, "a pavement round it");
            Assert.That(Covers(b, RoadMeshBuilder.AsphaltSubMesh, At(225f, back + 0.5f)), Is.False, "no asphalt beyond the pavement");
            Assert.That(Covers(b, RoadMeshBuilder.AsphaltSubMesh, At(270f, back + 0.5f)), Is.False, "nor beside it");
        }

        [Test]
        public void AJunctionOfPathsIsPavedAsThePathsAre()
        {
            foreach (string id in new[] { RoadPresets.PedestrianStreet, RoadPresets.Footpath })
            {
                CrossSection path = RoadPresets.Get(id);
                RoadMeshBuilder b = Junction((path, 0f), (path, 90f), (path, 180f));
                Assert.That(b.TrianglesOf(RoadMeshBuilder.AsphaltSubMesh).Count, Is.Zero, $"{id}: no asphalt");
                Assert.That(Covers(b, RoadMeshBuilder.PavementSubMesh, new float2(0.1f, 0.1f)), Is.True, $"{id}: paved over the node");
            }
        }

        [Test]
        public void ATramStreetsCornerIsRoundedOffInsideTheTramsCurve()
        {
            // #1325: standard-gauge track 18 m round a right angle would cross the pavement's corner.
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet);
            IntersectionGeometry.Arm tram = IntersectionGeometry.WithTram(default, street);
            float inner = -tram.TramTracks.x, trim = 18f + inner;
            RoadMeshBuilder mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(street, 0f, trim, atStart: true),
                Arm(street, 90f, trim, atStart: true),
            }));

            var centre = new float3(trim, 0f, trim);
            for (int degrees = 185; degrees <= 265; degrees += 10)
            {
                Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, centre + Dir(degrees) * 18f), Is.False, $"the rails at {degrees}°");
                Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, centre + Dir(degrees) * 16.7f), Is.False, $"the tram's side at {degrees}°");
            }

            // The kerbs would meet at the corner: cut off there, pavement behind it, and the outside of the bend keeps its corner.
            float kerb = street.CarriagewayEdges().y;
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, new float2(kerb + 0.5f, kerb + 0.5f)), Is.False, "the pavement's corner is rounded off");
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, new float2(kerb + 3f, kerb + 3f)), Is.True, "and lies behind it");
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, new float2(0.5f - kerb, 0.5f - kerb)), Is.False, "no pavement over the carriageway outside");
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, new float2(-kerb - 1f, -kerb - 1f)), Is.True, "the pavement outside");
        }

        [TestCase(RoadPresets.TramTrack, RoadMeshBuilder.GrassSubMesh)]
        [TestCase("core.tram-track-ballast", RoadMeshBuilder.BallastSubMesh)]
        public void TheBedOfTramTrackThatBendsFollowsTheRails(string kind, int bed)
        {
            CrossSection track = RoadPresets.Get(kind);
            IntersectionGeometry.Arm tram = IntersectionGeometry.WithTram(default, track);
            float inner = -tram.TramTracks.x, trim = 25f + inner;
            RoadMeshBuilder mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(track, 0f, trim, atStart: true),
                Arm(track, 90f, trim, atStart: true),
            }));

            var centre = new float3(trim, 0f, trim);
            for (int degrees = 185; degrees <= 265; degrees += 10)
            {
                Assert.That(Covers(mesh, bed, centre + Dir(degrees) * 25f), Is.True, $"under the inner rails at {degrees}°");
                Assert.That(Covers(mesh, bed, centre + Dir(degrees) * (25f + 2f * inner)), Is.True, $"under the outer rails at {degrees}°");
            }

            Assert.That(Covers(mesh, bed, float3.zero), Is.False, "nothing laid out at the corner the rails cut");
        }

        [Test]
        public void AJunctionOfTramTrackOnGrassIsGrassWithItsEdging()
        {
            CrossSection track = RoadPresets.Get(RoadPresets.TramTrack);
            Assume.That(RoadMeshBuilder.TrackLaneSurface(track), Is.EqualTo(Surface.Grass));
            RoadMeshBuilder b = Junction((track, 0f), (track, 150f), (track, 180f));
            Assert.That(Covers(b, RoadMeshBuilder.GrassSubMesh, new float2(0.1f, -0.1f)), Is.True, "grass over the node");
            Assert.That(b.TrianglesOf(RoadMeshBuilder.BallastSubMesh).Count, Is.Zero, "no bare bed");
            // The edging runs round the outside of the 180 degrees between the last arm and the first.
            Assert.That(Covers(b, RoadMeshBuilder.PavementSubMesh, new float2(0f, -(track.HalfWidth - 0.4f))), Is.True, "edging behind the node");

            // Two arms of it make a bend whose grass and edging run on through.
            RoadMeshBuilder bend = Junction((track, 0f), (track, 90f));
            Assert.That(bend.TrianglesOf(RoadMeshBuilder.GrassSubMesh).Count, Is.GreaterThan(0));
            Assert.That(bend.TrianglesOf(RoadMeshBuilder.BallastSubMesh).Count, Is.Zero);
        }

        /// <summary>Flat ground with a ridge 3 m high and about 12 m across, running north to south through x = 8.</summary>
        sealed class Ridge : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 3f * math.exp(-(p.x - 8f) * (p.x - 8f) / 36f);
                }
            }

            public void Dispose()
            {
            }
        }

        [Test]
        public void TheGroundNeverShowsThroughAJunctionOverARidge()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(512f, 512f, 2f), new Ridge()), "Ridge");
            try
            {
                CrossSection avenue = RoadPresets.Get(RoadPresets.Avenue);
                RoadMeshBuilder b = Junction((avenue, 0f), (avenue, 90f), (avenue, 180f), (avenue, 270f));
                IReadOnlyList<Vector3> vertices = b.Vertices;
                IReadOnlyList<int> triangles = b.TrianglesOf(RoadMeshBuilder.AsphaltSubMesh);
                Assert.That(triangles.Count, Is.GreaterThan(0));
                for (int i = 0; i + 2 < triangles.Count; i += 3)
                {
                    float3 a = vertices[triangles[i]], c = vertices[triangles[i + 1]], d = vertices[triangles[i + 2]];
                    // The middle of every piece and of its edges stands above the ground there (#1103, #1108).
                    foreach (float3 p in new[] { (a + c + d) / 3f, (a + c) * 0.5f, (c + d) * 0.5f, (d + a) * 0.5f })
                    {
                        Assert.That(p.y, Is.GreaterThan(MapSession.GroundHeight(p.x, p.z)), $"ground through the junction at {p.xz}");
                    }
                }
            }
            finally
            {
                MapSession.Close();
            }
        }

        /// <summary>Flat ground with a round hollow half a metre deep and some 30 m across, 27 m west of the node.</summary>
        sealed class Hollow : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 5f - 0.5f * math.exp(-math.distancesq(p, new float2(-27f, 0f)) / 144f);
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>
        /// Where a railway's tracks cross to the other side (#1729) its junction is over 100 m long, and its ballast once
        /// lay straight across a hollow, over the sleepers in it (#1750). A street's junction follows the ground too.
        /// </summary>
        [TestCase("core.tram-track-ballast", 55f, RoadMeshBuilder.BallastSubMesh)]
        [TestCase(RoadPresets.Avenue, 40f, RoadMeshBuilder.AsphaltSubMesh)]
        public void ALongJunctionFollowsTheGroundIntoAHollow(string preset, float trim, int surface)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(512f, 512f, 2f), new Hollow()), "Hollow");
            try
            {
                CrossSection section = RoadPresets.Get(preset);
                Assert.That(section, Is.Not.Null);
                var arms = new List<RoadMeshBuilder.JunctionArm> { Arm(section, 180f, trim, atStart: false), Arm(section, 0f, trim, atStart: true) };
                if (surface == RoadMeshBuilder.AsphaltSubMesh) arms.Add(Arm(section, 270f, 20f, atStart: true));
                RoadMeshBuilder b = Build(m => m.AddJunction(float3.zero, arms));
                IReadOnlyList<Vector3> vertices = b.Vertices;
                IReadOnlyList<int> triangles = b.TrianglesOf(surface);
                Assert.That(triangles.Count, Is.GreaterThan(0));
                Assert.That(Covers(b, surface, new float2(-27f, 1f)), Is.True, "the surface lies over the hollow");
                float highest = 0f;
                for (int i = 0; i + 2 < triangles.Count; i += 3)
                {
                    float3 a = vertices[triangles[i]], c = vertices[triangles[i + 1]], d = vertices[triangles[i + 2]];
                    foreach (float3 p in new[] { (a + c + d) / 3f, (a + c) * 0.5f, (c + d) * 0.5f, (d + a) * 0.5f })
                    {
                        highest = math.max(highest, p.y - MapSession.GroundHeight(p.x, p.z) - RoadMeshBuilder.AsphaltY);
                    }
                }

                // Sleepers lie this high above the ballast's level, on the ground's own height.
                Assert.That(highest, Is.LessThan(OpenSquare.Core.Rail.SleeperLayout.Top), "the surface stays below the sleepers");
            }
            finally
            {
                MapSession.Close();
            }
        }

        [Test]
        public void TwoPiecesOfADividedRoadWithMoreLanesOnOneKeepTheirMedianThroughTheNode()
        {
            CrossSection motorway = RoadPresets.Get(RoadPresets.MotorwayViaduct), expressway = RoadPresets.Get(RoadPresets.Motorway);
            Assume.That(motorway.Lanes.Count, Is.Not.EqualTo(expressway.Lanes.Count), "the lanes differ");
            Assume.That(motorway.Has(LaneType.Median) && expressway.Has(LaneType.Median));
            // Bent 10 degrees at the node, each cut back 3 m, as the first test's motorway.
            RoadMeshBuilder b = Build(m => m.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(motorway, 180f, 3f, atStart: false),
                Arm(expressway, 10f, 3f, atStart: true),
            }));

            // No plate fanned from the node; the median (raised, pavement) runs on, a metre out along each arm.
            Assert.That(CountNear(b, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(motorway)), float3.zero, 0.01f), Is.Zero, "no plate");
            Assert.That(Covers(b, RoadMeshBuilder.PavementSubMesh, At(10f, 1f)), Is.True, "the median runs on beyond the node");
            Assert.That(Covers(b, RoadMeshBuilder.PavementSubMesh, At(180f, 1f)), Is.True, "the median comes in to the node");
        }

        [Test]
        public void ARoadInAForkIsPushedOffItsPartner()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            float half = street.HalfWidth;
            RoadForks.Side[] sides = RoadForks.Plan(new[]
            {
                new RoadForks.Arm { Direction = new System.Numerics.Vector2(math.cos(math.radians(5f)), math.sin(math.radians(5f))), LeftHalf = half, RightHalf = half, Length = 120f, CanFork = true },
                new RoadForks.Arm { Direction = new System.Numerics.Vector2(math.cos(math.radians(-5f)), math.sin(math.radians(-5f))), LeftHalf = half, RightHalf = half, Length = 120f, CanFork = true },
            });
            Assume.That(sides[0].InFork);

            // The arm at +5 degrees lies left of the bisector (+z): none of it may reach across to -z.
            RoadMeshBuilder mesh = Build(b =>
            {
                b.ForkWarps.Add(new RoadMeshBuilder.ForkWarp { Node = float2.zero, Along = Dir(5f).xz, Side = sides[0] });
                b.AddSegment(Bezier3.Line(Dir(5f) * 2f, Dir(5f) * 120f), 118f, street);
            });

            foreach (Vector3 v in mesh.Vertices)
            {
                if (v.x < 80f) Assert.That(v.z, Is.GreaterThan(-0.3f), $"at x {v.x:0.0}");
            }
        }
    }
}
