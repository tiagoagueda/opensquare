using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The tram corridor's surface (#1134): one choice paves both tracks and the
    /// strip between them, tram tracks added to a road take it, it is priced by
    /// its surface, and the mesh lays the rails flush, in grass or on sleepers,
    /// with a band of it across a junction. No map is open, so the ground is flat.
    /// </summary>
    public class TramCorridorTests
    {
        static CrossSection TramStreet => RoadPresets.Get(RoadPresets.TramStreet);

        /// <summary>A two-way avenue with a planted median, tram tracks laid either side of it.</summary>
        static CrossSection TracksRoundAMedian => RoadPresets.Get(RoadPresets.TrolleybusAvenue).WithTramTracks(true);

        static IEnumerable<LaneSpec> Tracks(CrossSection section) => section.Lanes.Where(l => l.Type == LaneType.LightRail);

        [Test]
        public void TheCorridorRunsFromTheFirstTrackToTheLastWithTheStripsBetween()
        {
            CrossSection avenue = TracksRoundAMedian;
            Assume.That(avenue.Lanes.Count(l => l.Type == LaneType.LightRail), Is.EqualTo(2));
            Assert.That(avenue.TramCorridor(out int first, out int last), Is.True);
            Assert.That(avenue.Lanes[first].Type, Is.EqualTo(LaneType.LightRail));
            Assert.That(avenue.Lanes[last].Type, Is.EqualTo(LaneType.LightRail));
            Assert.That(avenue.Lanes[first + 1].Type, Is.EqualTo(LaneType.Median), "the median stays between the tracks");
            Assert.That(avenue.InTramCorridor(first + 1), Is.True);
            Assert.That(avenue.InTramCorridor(0), Is.False, "the pavement is not part of it");

            CrossSection plain = RoadPresets.Get(RoadPresets.LocalStreet);
            Assert.That(plain.TramCorridor(out _, out _), Is.False);
            Assert.That(plain.TramSurface(), Is.Null);
        }

        [Test]
        public void OneChoicePavesBothTracksAndTheStripBetweenThem()
        {
            CrossSection avenue = TracksRoundAMedian;
            avenue.TramCorridor(out int first, out int last);
            CrossSection grass = avenue.WithTramSurface(Surface.Grass);
            for (int i = first; i <= last; i++)
            {
                Assert.That(grass.Lanes[i].Surface, Is.EqualTo(Surface.Grass), $"strip {i}");
            }

            for (int i = 0; i < avenue.Lanes.Count; i++)
            {
                if (i >= first && i <= last) continue;
                Assert.That(grass.Lanes[i].Surface, Is.EqualTo(avenue.Lanes[i].Surface), $"strip {i} outside the corridor");
            }

            Assert.That(grass.TramSurface(), Is.EqualTo(Surface.Grass));
            Assert.That(avenue.TramSurface(), Is.EqualTo(Surface.Setts), "the input is left alone");
        }

        [Test]
        public void TheBuffersOutsideTheTracksAreNotRepaved()
        {
            CrossSection avenue = RoadPresets.Get(RoadPresets.TramAvenue);
            CrossSection calcada = avenue.WithTramSurface(Surface.Calcada);
            Assert.That(Tracks(calcada).All(l => l.Surface == Surface.Calcada), Is.True);
            Assert.That(calcada.Lanes.Where(l => l.Type == LaneType.Buffer).Select(l => l.Surface),
                Is.EqualTo(avenue.Lanes.Where(l => l.Type == LaneType.Buffer).Select(l => l.Surface)));
            Assert.That(calcada.Lanes.Count, Is.EqualTo(avenue.Lanes.Count));
        }

        [Test]
        public void TramTracksAddedToARoadTakeTheChosenSurfaceAndSettsByDefault()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            Assert.That(Tracks(RoadSupplements.Apply(street, RoadSupplement.TramTracks, true)).All(l => l.Surface == Surface.Setts), Is.True);
            CrossSection concrete = RoadSupplements.Toggle(street, RoadSupplement.TramTracks, Surface.Concrete);
            Assert.That(Tracks(concrete).Count(), Is.EqualTo(2));
            Assert.That(Tracks(concrete).All(l => l.Surface == Surface.Concrete), Is.True);
            Assert.That(RoadSupplements.Toggle(concrete, RoadSupplement.TramTracks, Surface.Grass).Has(LaneType.LightRail), Is.False, "toggling takes them up");
            Assert.That(RoadSupplements.PaveTramCorridor(street, Surface.Pavers).TramSurface(), Is.EqualTo(Surface.Pavers), "a street without tracks gets them");
        }

        [Test]
        public void TheLaneEditorOffersEveryCorridorSurfaceForATramStrip()
        {
            Assert.That(LaneStripChoices.TramSurfaces.Length, Is.EqualTo(7));
            foreach (Surface surface in LaneStripChoices.TramSurfaces)
            {
                Assert.That(LaneStripChoices.Surfaces(LaneType.LightRail), Has.Member(surface));
                Assert.That(LaneStripChoices.TramSurfaceName(surface), Is.Not.Empty);
            }

            Assert.That(LaneStripChoices.Surfaces(LaneType.LightRail), Has.Member(Surface.Pavers));
            Assert.That(LaneStripChoices.Surfaces(LaneType.LightRail), Has.Member(Surface.Calcada));
        }

        [Test]
        public void TheJunctionGridNamesATramSurfaceAndRefusesNonsense()
        {
            Assert.That(RoadSupplements.TryParseSpec("TramTracks:Grass", out RoadSupplement s, out Surface? surface), Is.True);
            Assert.That(s, Is.EqualTo(RoadSupplement.TramTracks));
            Assert.That(surface, Is.EqualTo(Surface.Grass));
            Assert.That(RoadSupplements.TryParseSpec("BusLanes", out s, out surface), Is.True);
            Assert.That(surface, Is.Null);
            Assert.That(RoadSupplements.TryParseSpec("TramTracks:Lava", out _, out _), Is.False);
            Assert.That(RoadSupplements.TryParseSpec("BusLanes:Grass", out _, out _), Is.False, "only tram tracks take a surface");
            Assert.That(RoadSupplements.TryParseSpec("TramTracks:Grass:Setts", out _, out _), Is.False);
            Assert.That(RoadSupplements.TryParseSpec("Nothing", out _, out _), Is.False);
            Assert.That(RoadSupplements.TryParseSpec("200", out _, out _), Is.False);

            // A kind with tram tracks already keeps them where they are, repaved.
            CrossSection avenue = RoadPresets.Get(RoadPresets.TramAvenue);
            CrossSection grass = RoadSupplements.ApplySpec(avenue, RoadSupplement.TramTracks, Surface.Grass);
            Assert.That(grass.Lanes.Select(l => l.Type), Is.EqualTo(avenue.Lanes.Select(l => l.Type)));
            Assert.That(grass.TramSurface(), Is.EqualTo(Surface.Grass));
        }

        [Test]
        public void ACorridorIsPricedByItsSurface()
        {
            CrossSection street = TramStreet;
            long grass = RoadCosts.Build(street.WithTramSurface(Surface.Grass), 1000.0).Total;
            long setts = RoadCosts.Build(street.WithTramSurface(Surface.Setts), 1000.0).Total;
            Assert.That(grass, Is.LessThan(setts), "grass is cheap to lay, setts dear");
            Assert.That(RoadCosts.Upgrade(street, street.WithTramSurface(Surface.Concrete), 100.0).Total, Is.GreaterThan(0), "repaving costs something");
        }

        // ---------- the mesh ----------

        static RoadMeshBuilder Segment(CrossSection section)
        {
            var builder = new RoadMeshBuilder();
            builder.AddSegment(Bezier3.Line(new float3(0f, 0f, 0f), new float3(0f, 0f, 30f)), 30f, section);
            return builder;
        }

        static float RailTop(RoadMeshBuilder mesh)
        {
            IReadOnlyList<Vector3> vertices = mesh.Vertices;
            float top = float.MinValue;
            foreach (int i in mesh.TrianglesOf(RoadMeshBuilder.RailSubMesh)) top = math.max(top, vertices[i].y);
            return top;
        }

        [Test]
        public void RailsLieFlushInHardSurfacesShowInGrassAndStandOnSleepersInBallast()
        {
            foreach (Surface hard in new[] { Surface.Setts, Surface.Asphalt, Surface.Concrete, Surface.Pavers, Surface.Calcada })
            {
                Assert.That(RoadMeshBuilder.RailBedOf(hard), Is.EqualTo(RoadMeshBuilder.TramRailBed.Flush), hard.ToString());
                Assert.That(RailTop(Segment(TramStreet.WithTramSurface(hard))), Is.EqualTo(RoadMeshBuilder.AsphaltY + 0.01f).Within(1e-4f), hard.ToString());
            }

            float grass = RailTop(Segment(TramStreet.WithTramSurface(Surface.Grass)));
            float ballast = RailTop(Segment(TramStreet.WithTramSurface(Surface.Ballast)));
            Assert.That(grass, Is.GreaterThan(RoadMeshBuilder.AsphaltY + 0.02f), "the rail heads show above the grass");
            Assert.That(ballast, Is.GreaterThan(grass), "on ballast the rails stand on sleepers");

            // Sleepers are drawn with the kerbs' material: more of it on ballast than in setts.
            int sleepersBallast = Segment(TramStreet.WithTramSurface(Surface.Ballast)).TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count;
            int sleepersSetts = Segment(TramStreet.WithTramSurface(Surface.Setts)).TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count;
            Assert.That(sleepersBallast, Is.GreaterThan(sleepersSetts));
        }

        [Test]
        public void PaversAndCalcadaHaveTheirOwnSurfaces()
        {
            Assert.That(RoadMeshBuilder.SurfaceSubMesh(Surface.Pavers), Is.EqualTo(RoadMeshBuilder.PaversSubMesh));
            Assert.That(RoadMeshBuilder.SurfaceSubMesh(Surface.Calcada), Is.EqualTo(RoadMeshBuilder.CalcadaSubMesh));
            Assert.That(Segment(TramStreet.WithTramSurface(Surface.Pavers)).TrianglesOf(RoadMeshBuilder.PaversSubMesh).Count, Is.GreaterThan(0));
            Assert.That(Segment(TramStreet.WithTramSurface(Surface.Calcada)).TrianglesOf(RoadMeshBuilder.CalcadaSubMesh).Count, Is.GreaterThan(0));
        }

        [Test]
        public void TheStripBetweenTheTracksLiesLowInTheCorridorsSurface()
        {
            CrossSection avenue = TracksRoundAMedian.WithTramSurface(Surface.Grass);
            avenue.TramCorridor(out int first, out _);
            Assert.That(RoadMeshBuilder.IsRaisedStrip(avenue, first + 1), Is.False, "the median between the tracks is part of the bed");
            Assert.That(RoadMeshBuilder.IsRaisedStrip(avenue, 0), Is.True, "the pavement keeps its kerb");
        }

        static float3 Dir(float degrees)
        {
            float r = math.radians(degrees);
            return new float3(math.cos(r), 0f, math.sin(r));
        }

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

        [Test]
        public void AJunctionTakesTheCorridorsSurfaceWhereTheTracksCrossIt()
        {
            CrossSection tram = TramStreet.WithTramSurface(Surface.Pavers), street = RoadPresets.Get(RoadPresets.LocalStreet);
            var builder = new RoadMeshBuilder();
            builder.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(tram, 0f, 8f, atStart: true), Arm(tram, 180f, 8f, atStart: false),
                Arm(street, 90f, 8f, atStart: true), Arm(street, 270f, 8f, atStart: false),
            });

            // An asphalt plate: pavers are laid across it, grass is not (cars cross there), and asphalt needs no band.
            Assert.That(builder.TramBand(Surface.Pavers, roadsCross: true, out int sub), Is.True);
            Assert.That(sub, Is.EqualTo(RoadMeshBuilder.PaversSubMesh));
            Assert.That(builder.TramBand(Surface.Grass, roadsCross: true, out _), Is.False);
            Assert.That(builder.TramBand(Surface.Asphalt, roadsCross: true, out _), Is.False);

            int before = builder.TrianglesOf(RoadMeshBuilder.PaversSubMesh).Count;
            builder.AddTramBand(Bezier3.Line(new float3(-8f, 0f, 0f), new float3(8f, 0f, 0f)), 1.435f, Surface.Pavers, roadsCross: true, deck: false);
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.PaversSubMesh).Count, Is.GreaterThan(before));
        }

        [Test]
        public void TrackOnGrassMeetingTrackOnGrassNeedsNoBand()
        {
            CrossSection track = RoadPresets.Get(RoadPresets.TramTrack);
            Assume.That(track.TramSurface(), Is.EqualTo(Surface.Grass));
            var builder = new RoadMeshBuilder();
            builder.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(track, 0f, 6f, atStart: true), Arm(track, 120f, 6f, atStart: true), Arm(track, 240f, 6f, atStart: true),
            });

            Assert.That(builder.TramBand(Surface.Grass, roadsCross: false, out _), Is.False, "the plate is grass already");
            Assert.That(builder.TramBand(Surface.Setts, roadsCross: false, out _), Is.True);
        }
    }
}
