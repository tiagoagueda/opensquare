using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Each kerb of a road with its own parking layout (#585): the model, its
    /// edits, the lanes and prices that follow it, the save, and a road saved
    /// as a preset file.
    /// </summary>
    public class KerbSidesTests
    {
        /// <summary>The local street with parking on both kerbs (left strip first).</summary>
        static CrossSection Street() => RoadPresets.Get(RoadPresets.LocalStreetParking);

        static int[] ParkingStrips(CrossSection s) =>
            Enumerable.Range(0, s.Lanes.Count).Where(i => s.Lanes[i].Type == LaneType.Parking).ToArray();

        static int LeftStrip(CrossSection s) => ParkingStrips(s).First(i => !s.IsRightOfMiddle(i));

        static int RightStrip(CrossSection s) => ParkingStrips(s).First(i => s.IsRightOfMiddle(i));

        [Test]
        public void OneKerbGetsItsOwnLayoutAndOnlyItsStripsChange()
        {
            CrossSection street = Street();
            Assume.That(ParkingStrips(street), Has.Length.EqualTo(2));
            CrossSection angled = KerbParkingChoices.SetLayout(street, ParkingLayout.Angled, RoadSide.Left);
            Assert.That(angled.Validate(), Is.Empty);
            Assert.That(angled.KerbPerSide, Is.True);
            Assert.That(angled.Lanes[LeftStrip(angled)].Width, Is.EqualTo(4.8f).Within(1e-4f), "the left strip deepens");
            Assert.That(angled.Lanes[RightStrip(angled)].Width, Is.EqualTo(2.2f).Within(1e-4f), "the right one stays");
            Assert.That(angled.KerbOf(LeftStrip(angled)).Layout, Is.EqualTo(ParkingLayout.Angled));
            Assert.That(angled.KerbOf(RightStrip(angled)).Layout, Is.EqualTo(ParkingLayout.Parallel));

            CrossSection taxis = KerbParkingChoices.ToggleReserved(angled, BayUse.Taxi, RoadSide.Right);
            Assert.That(taxis.KerbOn(true).Taxi, Is.EqualTo(1));
            Assert.That(taxis.KerbOn(false).Taxi, Is.EqualTo(0));
            Assert.That(taxis.KerbOn(false).Layout, Is.EqualTo(ParkingLayout.Angled), "the left kerb keeps its own");

            // Back to one layout: the other kerb made the same, or both set from the road menu.
            CrossSection matched = KerbParkingChoices.MatchKerbs(taxis, RoadSide.Left);
            Assert.That(matched.KerbPerSide, Is.False);
            Assert.That(matched.Kerb.Layout, Is.EqualTo(ParkingLayout.Angled));
            Assert.That(matched.Kerb.Taxi, Is.EqualTo(0));
            Assert.That(ParkingStrips(matched).Select(i => matched.Lanes[i].Width), Is.All.EqualTo(4.8f).Within(1e-4f));
            Assert.That(KerbParkingChoices.SetLayout(taxis, ParkingLayout.Perpendicular).KerbOn(false).Layout, Is.EqualTo(ParkingLayout.Perpendicular));
            Assert.That(KerbParkingChoices.SetLayout(angled, ParkingLayout.Parallel, RoadSide.Left).KerbPerSide, Is.False,
                "the two kerbs alike again are one layout");
        }

        [Test]
        public void MirroringAndReversingSwapTheKerbs()
        {
            CrossSection two = KerbParkingChoices.SetLayout(Street(), ParkingLayout.Perpendicular, RoadSide.Right);
            foreach (CrossSection turned in new[] { two.Mirrored(), two.Reversed() })
            {
                Assert.That(turned.KerbPerSide, Is.True);
                Assert.That(turned.KerbOf(LeftStrip(turned)).Layout, Is.EqualTo(ParkingLayout.Perpendicular), "the deep strip is now on the left");
                Assert.That(turned.Lanes[LeftStrip(turned)].Width, Is.EqualTo(5f).Within(1e-4f));
                Assert.That(turned.KerbOf(RightStrip(turned)).Layout, Is.EqualTo(ParkingLayout.Parallel));
            }

            CrossSection copy = two.Clone();
            Assert.That(copy.KerbPerSide, Is.True);
            Assert.That(copy.LeftKerb, Is.EqualTo(two.LeftKerb));
            Assert.That(LaneDraft.Same(two, Street()), Is.False);
            Assert.That(LaneDraft.Same(KerbParkingChoices.ToggleReserved(Street(), BayUse.Loading, RoadSide.Left), Street()), Is.False,
                "reserved bays on one kerb are a change to rebuild");
        }

        [Test]
        public void EachParkingLaneCarriesItsOwnKerb()
        {
            CrossSection section = KerbParkingChoices.SetReserved(
                KerbParkingChoices.SetLayout(Street(), ParkingLayout.Angled, RoadSide.Left), BayUse.Taxi, 1, RoadSide.Right);
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(200, 0, 0) });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(float3.zero, new float3(200, 0, 0)), Section = section });
            input.ShapeJunctions();
            LaneNetwork network = LaneNetworkBuilder.Build(input);
            NetLane left = network.Lanes.Single(l => l.Type == LaneType.Parking && l.Index == LeftStrip(section));
            NetLane right = network.Lanes.Single(l => l.Type == LaneType.Parking && l.Index == RightStrip(section));
            Assert.That(left.Kerb.Layout, Is.EqualTo(ParkingLayout.Angled));
            Assert.That(left.Kerb.Taxi, Is.EqualTo(0));
            Assert.That(right.Kerb.Layout, Is.EqualTo(ParkingLayout.Parallel));
            Assert.That(right.Kerb.Taxi, Is.EqualTo(1));
        }

        [Test]
        public void OnlyTheKerbWithChargingBaysPaysForChargers()
        {
            CrossSection oneSide = KerbParkingChoices.SetCharger(Street(), ChargerKind.DcFast, RoadSide.Right);
            Assert.That(oneSide.KerbOn(true).EvCharging, Is.EqualTo(2));
            Assert.That(oneSide.KerbOn(false).EvCharging, Is.EqualTo(0));
            RoadCostQuantities q = RoadCosts.Quantities(oneSide, 100.0);
            Assert.That(q.ChargePoints, Is.EqualTo(2), "two bays per 100 m on one kerb");
            Assert.That(q.Charger, Is.EqualTo(ChargerKind.DcFast));
            CrossSection both = KerbParkingChoices.SetCharger(Street(), ChargerKind.DcFast);
            Assert.That(RoadCosts.Quantities(both, 100.0).ChargePoints, Is.EqualTo(4));
        }

        [Test]
        public void EachKerbIsSavedAndOlderSavesHaveOneLayout()
        {
            using var world = new World("kerb sides");
            EntityManager em = world.EntityManager;
            const float z = -900f;
            RoadNetworkEditor.BuildRoad(em, Bezier3.Line(new float3(0f, 0f, z), new float3(300f, 0f, z)), Street(), TerraformContext.ScenarioEditor, out _);
            Entity segment = RoadNetworkEditor.FindSegment(em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _);
            CrossSection two = KerbParkingChoices.ToggleReserved(
                KerbParkingChoices.SetLayout(SegmentCrossSection.Read(em, segment), ParkingLayout.Angled, RoadSide.Left), BayUse.Disabled, RoadSide.Right);
            Assert.That(RoadNetworkEditor.SetCrossSection(em, segment, two, TerraformContext.ScenarioEditor, out _), Is.True);
            CrossSection Loaded() => SegmentCrossSection.Read(em, RoadNetworkEditor.FindSegment(em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _));
            Assert.That(Loaded().KerbPerSide, Is.True, "written onto the segment");

            var sections = new SaveSection[] { new RoadSaveSection(), new JunctionSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, warnings);
            WorldSaver.Restore(em, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
            CrossSection loaded = Loaded();
            Assert.That(loaded.KerbPerSide, Is.True);
            Assert.That(loaded.KerbOn(false).Layout, Is.EqualTo(ParkingLayout.Angled));
            Assert.That(loaded.KerbOn(true).Disabled, Is.EqualTo(1));
            Assert.That(loaded.KerbOn(false).Disabled, Is.EqualTo(0));

            // The same save written before version 9: the left kerb's flag and its 8 bytes, and (version 11) the centre line and return rail and (version 13) the link flag, were not there.
            var older = new List<SaveChunk>();
            foreach (SaveChunk c in chunks)
            {
                if (c.Id != "core.junctions")
                {
                    older.Add(c);
                    continue;
                }

                var data = new byte[c.Data.Length - 16]; // and (version 15, #1177) the conductor rail's side and contact, and (version 16, #935) the motorcycle bays
                System.Array.Copy(c.Data, data, data.Length);
                older.Add(new SaveChunk(c.Id, 8, data));
            }

            WorldSaver.Restore(em, older, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(Loaded().KerbPerSide, Is.False, "an older save has one layout per road");
            Assert.That(Loaded().Kerb.Disabled, Is.EqualTo(1), "the road's own (the right kerb's) layout");
        }

        [Test]
        public void MotorcycleBaysAreSavedForEachKerb()
        {
            // Issue #935: the kerbs differ in nothing but their bays for motorcycles.
            using var world = new World("motorcycle bays");
            EntityManager em = world.EntityManager;
            const float z = -900f;
            RoadNetworkEditor.BuildRoad(em, Bezier3.Line(new float3(0f, 0f, z), new float3(300f, 0f, z)), Street(), TerraformContext.ScenarioEditor, out _);
            Entity segment = RoadNetworkEditor.FindSegment(em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _);
            CrossSection left = KerbParkingChoices.ToggleReserved(SegmentCrossSection.Read(em, segment), BayUse.Motorcycle, RoadSide.Left);
            Assert.That(RoadNetworkEditor.SetCrossSection(em, segment, left, TerraformContext.ScenarioEditor, out _), Is.True);

            var sections = new SaveSection[] { new RoadSaveSection(), new JunctionSaveSection() };
            var warnings = new List<string>();
            WorldSaver.Restore(em, WorldSaver.Capture(em, sections, warnings), sections, warnings);
            Assert.That(warnings, Is.Empty);
            CrossSection loaded = SegmentCrossSection.Read(em, RoadNetworkEditor.FindSegment(em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _));
            Assert.That(loaded.KerbPerSide, Is.True);
            Assert.That(loaded.KerbOn(false).Motorcycle, Is.EqualTo(left.KerbOn(false).Motorcycle).And.GreaterThan(0));
            Assert.That(loaded.KerbOn(true).Motorcycle, Is.EqualTo(0));
        }

        [Test]
        public void ABuiltRoadIsSavedAsAPresetFileThatReadsBack()
        {
            CrossSection built = KerbParkingChoices.SetCharger(
                KerbParkingChoices.SetLayout(Street(), ParkingLayout.Perpendicular, RoadSide.Left), ChargerKind.AcFast, RoadSide.Right);
            built = built.SetTurns(built.Lanes.FindIndex(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward), TurnMask.Left | TurnMask.Straight);
            built = RoadSupplements.Apply(built, RoadSupplement.WaterMain, true);

            var problems = new List<string>();
            string text = RoadPresetExport.ToFile(built, "Rua da Prata", TrafficSide.Right, problems);
            Assert.That(text, Is.Not.Null, string.Join("\n", problems));
            StringAssert.Contains("[\"player.rua-da-prata\"]", text);
            StringAssert.Contains("left_parking = \"perpendicular\"", text);
            StringAssert.Contains("\"water\"", text);

            var roads = new List<RoadPresetData>();
            var errors = new List<string>();
            RoadPresetFile.Parse("test", text, roads, new List<RailCrossSection>(), errors);
            Assert.That(errors, Is.Empty);
            CrossSection again = RoadPresetLoader.ToCrossSection(roads.Single(), errors);
            Assert.That(errors, Is.Empty);
            Assert.That(again.Lanes, Is.EqualTo(built.Lanes), "the same strips and markings");
            Assert.That(again.KerbPerSide, Is.True);
            Assert.That(KerbParking.Alike(again.KerbOn(false), built.KerbOn(false)), Is.True);
            Assert.That(KerbParking.Alike(again.KerbOn(true), built.KerbOn(true)), Is.True);
            Assert.That(RoadSupplements.Has(again, RoadSupplement.WaterMain), Is.True);

            // Built for left-hand traffic, the file is the right-hand road presets are written as.
            string mirrored = RoadPresetExport.ToFile(built.Mirrored(), "Rua da Prata", TrafficSide.Left, problems);
            Assert.That(mirrored, Is.EqualTo(text));

            Assert.That(RoadPresetExport.IdFor("  Rua Áurea, nº 2 "), Is.EqualTo("player.rua-aurea-n-2"));
            Assert.That(RoadPresetExport.IdFor("!!!"), Is.EqualTo("player.road"));
        }
    }
}
