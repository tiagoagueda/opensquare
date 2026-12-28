using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>What the lane editor (issue #159) offers for each strip. Plain .NET.</summary>
    public class LaneStripChoicesTests
    {
        [Test]
        public void ThePaletteLeavesOutRoadworksAndRailwayTrack()
        {
            Assert.That(LaneStripChoices.Palette, Has.Member(LaneType.Driving));
            Assert.That(LaneStripChoices.Palette, Has.Member(LaneType.Sidewalk));
            Assert.That(LaneStripChoices.Palette, Has.No.Member(LaneType.Construction));
            Assert.That(LaneStripChoices.Palette, Has.No.Member(LaneType.Rail));
            Assert.That(LaneStripChoices.Offered(LaneType.Bus), Is.True);
            Assert.That(LaneStripChoices.Offered(LaneType.Rail), Is.False);
        }

        // ---- separate paths (#1759) --------------------------------------------

        [Test]
        public void APathIsOfferedStripsForWalkingAndCyclingOnly()
        {
            foreach (string id in new[] { RoadPresets.CycleTrack, RoadPresets.Footpath, RoadPresets.SharedPath, RoadPresets.Trail })
            {
                CrossSection path = RoadPresets.Get(id);
                Assert.That(LaneStripChoices.IsPath(path), Is.True, id);
                Assert.That(LaneStripChoices.PaletteFor(path), Is.EquivalentTo(new[] { LaneType.Biking, LaneType.Sidewalk, LaneType.Planting, LaneType.Buffer }), id);
                foreach (LaneType type in new[] { LaneType.Driving, LaneType.Bus, LaneType.Parking, LaneType.LightRail, LaneType.Rail, LaneType.SharedLeftTurn, LaneType.Median, LaneType.Shoulder })
                {
                    Assert.That(LaneStripChoices.OfferedOn(path, type), Is.False, $"{id} {type}");
                    Assert.That(LaneStripChoices.NotOnPaths(type), Is.True, type.ToString());
                }

                Assert.That(LaneStripChoices.OfferedOn(path, LaneType.Sidewalk) && LaneStripChoices.OfferedOn(path, LaneType.Biking), Is.True, id);
            }
        }

        [Test]
        public void AStreetIsOfferedEveryStrip()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            Assert.That(LaneStripChoices.IsPath(street), Is.False);
            Assert.That(LaneStripChoices.PaletteFor(street), Is.EqualTo(LaneStripChoices.Palette));
            Assert.That(LaneStripChoices.OfferedOn(street, LaneType.Driving), Is.True);
            Assert.That(LaneStripChoices.OfferedOn(street, LaneType.Rail), Is.False, "as before: railway track is laid with the railway presets");
        }

        [Test]
        public void APathIsRefusedStripsForVehicles()
        {
            CrossSection path = RoadPresets.Get(RoadPresets.SharedPath);
            Assert.That(LaneStripChoices.PathRefusal(path, path), Is.Null, "the same path");
            Assert.That(LaneStripChoices.PathRefusal(path, path.InsertLane(0, LaneType.Sidewalk)), Is.Null, "a wider walk");
            Assert.That(LaneStripChoices.PathRefusal(path, path.InsertLane(0, LaneType.Planting)), Is.Null, "trees beside it");
            Assert.That(LaneStripChoices.PathRefusal(path, path.InsertLane(0, LaneType.Buffer)), Is.Null);
            foreach (LaneType type in new[] { LaneType.Driving, LaneType.Bus, LaneType.Parking, LaneType.LightRail, LaneType.SharedLeftTurn, LaneType.Median, LaneType.Shoulder })
            {
                Assert.That(LaneStripChoices.PathRefusal(path, path.InsertLane(0, type)), Is.Not.Null, $"added: {type}");
                Assert.That(LaneStripChoices.PathRefusal(path, path.SetLaneType(0, type)), Is.Not.Null, $"retyped: {type}");
            }
        }

        [Test]
        public void APathUpgradedToAStreetIsNotRefused()
        {
            // The road tool's upgrade sends the street's whole cross-section: its class is the street's.
            CrossSection path = RoadPresets.Get(RoadPresets.Footpath), street = RoadPresets.Get(RoadPresets.LocalStreet);
            Assert.That(street.Class, Is.Not.EqualTo(RoadClass.Footway));
            Assert.That(LaneStripChoices.PathRefusal(path, street), Is.Null);
            Assert.That(LaneStripChoices.PathRefusal(street, path), Is.Null, "nor a street made a path");
        }

        [Test]
        public void APathKeepsWhatItHasAlreadyButGetsNoMoreOfIt()
        {
            // A tram through a pedestrian street, or a path from before the rule with a car lane.
            CrossSection tram = RoadPresets.Get(RoadPresets.PedestrianStreet).InsertLane(1, LaneType.LightRail);
            Assert.That(LaneStripChoices.IsPath(tram), Is.True);
            Assert.That(LaneStripChoices.PaletteFor(tram), Has.Member(LaneType.LightRail), "shown, since it has one");
            Assert.That(LaneStripChoices.OfferedOn(tram, LaneType.LightRail), Is.False, "but not for a new strip");
            Assert.That(LaneStripChoices.PathRefusal(tram, tram.InsertLane(0, LaneType.Sidewalk)), Is.Null, "its other strips change as before");
            Assert.That(LaneStripChoices.PathRefusal(tram, tram.RemoveLane(1)), Is.Null, "and the track can go");
            Assert.That(LaneStripChoices.PathRefusal(tram, tram.InsertLane(1, LaneType.LightRail)), Is.Not.Null, "no second track");
            Assert.That(LaneStripChoices.PathRefusal(tram, tram.InsertLane(0, LaneType.Driving)), Is.Not.Null);
        }

        [Test]
        public void EveryTypeHasAPictogramANameAndOffersItsUsualSurface()
        {
            foreach (LaneType type in System.Enum.GetValues(typeof(LaneType)))
            {
                Assert.That(LaneStripChoices.Icon(type), Is.Not.Empty, type.ToString());
                Assert.That(LaneStripChoices.Name(type), Is.Not.Empty, type.ToString());
                Assert.That(LaneStripChoices.Surfaces(type), Has.Member(type.DefaultSurface()), type.ToString());
            }
        }

        [Test]
        public void VehicleLanesAreNeverOfferedGrass()
        {
            foreach (LaneType type in new[] { LaneType.Driving, LaneType.Bus, LaneType.Biking, LaneType.Parking, LaneType.SharedLeftTurn })
            {
                foreach (Surface surface in LaneStripChoices.Surfaces(type))
                {
                    Assert.That(SurfaceInfo.Of(surface).Drivable, Is.True, $"{type} {surface}");
                }
            }
        }

        [Test]
        public void DirectedStripsRunOneWayAndTheRestBothWays()
        {
            Assert.That(LaneStripChoices.Directions(LaneType.Driving), Is.EqualTo(new[] { LaneDirection.Forward, LaneDirection.Backward }));
            Assert.That(LaneStripChoices.Directions(LaneType.Parking), Is.EqualTo(new[] { LaneDirection.Forward, LaneDirection.Backward }));
            Assert.That(LaneStripChoices.Directions(LaneType.Sidewalk), Is.EqualTo(new[] { LaneDirection.Both }));
            Assert.That(LaneStripChoices.Directions(LaneType.Median), Is.EqualTo(new[] { LaneDirection.Both }));
            Assert.That(LaneStripChoices.Directions(LaneType.Rail), Has.Member(LaneDirection.Both));
            Assert.That(LaneStripChoices.HasTurns(LaneType.Driving), Is.True);
            Assert.That(LaneStripChoices.HasTurns(LaneType.Parking), Is.False);
            Assert.That(LaneStripChoices.HasTurns(LaneType.Sidewalk), Is.False);
        }

        [Test]
        public void WidthStepsSnapToTheGridAndStayInBounds()
        {
            Assert.That(LaneStripChoices.StepWidth(LaneType.Driving, 3.5f, true), Is.EqualTo(3.75f).Within(1e-4f));
            Assert.That(LaneStripChoices.StepWidth(LaneType.Driving, 3.5f, false), Is.EqualTo(3.25f).Within(1e-4f));
            Assert.That(LaneStripChoices.StepWidth(LaneType.Driving, 3.3f, true), Is.EqualTo(3.5f).Within(1e-4f));
            Assert.That(LaneStripChoices.StepWidth(LaneType.Driving, 3.3f, false), Is.EqualTo(3.25f).Within(1e-4f));
            Assert.That(LaneStripChoices.StepWidth(LaneType.Driving, 2.75f, false), Is.EqualTo(LaneType.Driving.MinWidth()));
            float max = LaneStripChoices.MaxWidth(LaneType.Buffer);
            Assert.That(LaneStripChoices.StepWidth(LaneType.Buffer, max, true), Is.EqualTo(max).Within(1e-4f));
        }

        [Test]
        public void TurnMarkingsAndDirectionsHaveGameIcons()
        {
            foreach (TurnMask turn in LaneStripChoices.Turns)
            {
                Assert.That(LaneStripChoices.TurnIcon(turn), Does.StartWith("os-turn-"), turn.ToString());
            }

            Assert.That(LaneStripChoices.DirectionIcon(LaneDirection.Forward), Is.EqualTo("os-lane-forward"));
        }

        [Test]
        public void WalkingStripsCanBeDirtAndCycleStripsTakeTheNaturalAndOldSurfaces()
        {
            Assert.That(LaneStripChoices.Surfaces(LaneType.Sidewalk), Has.Member(Surface.Dirt));
            Assert.That(LaneStripChoices.Surfaces(LaneType.Sidewalk), Has.Member(Surface.Gravel));
            foreach (Surface surface in new[] { Surface.Gravel, Surface.Dirt, Surface.Setts })
            {
                Assert.That(LaneStripChoices.Surfaces(LaneType.Biking), Has.Member(surface), surface.ToString());
            }

            Assert.That(LaneStripChoices.Surfaces(LaneType.Biking), Has.No.Member(Surface.Grass));
            Assert.That(LaneStripChoices.Surfaces(LaneType.Biking), Has.No.Member(Surface.Ballast));
        }

        [Test]
        public void EveryOfferedSurfaceHasAPictogramAndAName()
        {
            foreach (LaneType type in LaneStripChoices.Palette)
            {
                foreach (Surface surface in LaneStripChoices.Surfaces(type))
                {
                    Assert.That(LaneStripChoices.SurfaceIcon(surface), Is.Not.EqualTo("circle"), $"{type} {surface}");
                    Assert.That(LaneStripChoices.SurfaceName(surface), Is.Not.Empty, $"{type} {surface}");
                }
            }
        }

        [Test]
        public void StripWidthsShowCentimetres()
        {
            Assert.That(DisplayUnits.StripWidth(3.25, UnitSystem.Metric), Does.Contain("3").And.Contain("25"));
            Assert.That(DisplayUnits.StripWidth(3.5, UnitSystem.Imperial), Does.Contain("11.5"));
        }
    }
}
