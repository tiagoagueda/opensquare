using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>Mud on dirt and gravel lanes in the rain, and the step-free rule for paths (#1138).</summary>
    public class RoadMudTests
    {
        static WeatherState Wet(float wetness, float temperature = 12f) =>
            new WeatherState { GroundWetness = wetness, Temperature = temperature };

        [Test]
        public void DryAndDampGroundMakesNoMudAndSoakedGroundMakesTheMost()
        {
            Assert.That(RoadMud.Level(Wet(0f)), Is.EqualTo(0f));
            Assert.That(RoadMud.Level(Wet(RoadMud.DampLimit)), Is.EqualTo(0f));
            Assert.That(RoadMud.Level(Wet(RoadMud.SoakedAt)), Is.EqualTo(1f));
            Assert.That(RoadMud.Level(Wet(1f)), Is.EqualTo(1f));
            Assert.That(RoadMud.Level(Wet(0.5f)), Is.InRange(0.3f, 0.7f));
        }

        [Test]
        public void FrozenGroundMakesNoMud()
        {
            Assert.That(RoadMud.Level(Wet(1f, -3f)), Is.EqualTo(0f));
        }

        [Test]
        public void TheLevelDriesStepByStep()
        {
            float last = 2f;
            for (float wetness = 1f; wetness >= 0f; wetness -= 0.05f)
            {
                float level = RoadMud.Level(Wet(wetness));
                Assert.That(level, Is.LessThanOrEqualTo(last));
                last = level;
            }
        }

        [Test]
        public void FullMudHalvesSpeedOnDirtAndTakesAQuarterOfThatOnGravel()
        {
            Assert.That(RoadMud.SpeedFactor(1f, MudClass.Dirt), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(RoadMud.SpeedFactor(1f, MudClass.Gravel), Is.EqualTo(0.875f).Within(1e-5f));
            Assert.That(RoadMud.SpeedFactor(1f, MudClass.None), Is.EqualTo(1f));
            Assert.That(RoadMud.SpeedFactor(0f, MudClass.Dirt), Is.EqualTo(1f));
            Assert.That(RoadMud.SpeedFactor(1f, MudClass.Dirt, slows: false), Is.EqualTo(1f), "rails are not slowed");
        }

        [Test]
        public void MudDarkensDirtAndGravelButNotPavedSurfaces()
        {
            Assert.That(RoadMud.ColourFactor(0f, MudClass.Dirt), Is.EqualTo(1f));
            Assert.That(RoadMud.ColourFactor(1f, MudClass.Dirt), Is.EqualTo(0.6f).Within(1e-5f));
            Assert.That(RoadMud.ColourFactor(1f, MudClass.Gravel), Is.EqualTo(0.9f).Within(1e-5f), "gravel a quarter as dark");
            Assert.That(RoadMud.ColourFactor(1f, MudClass.None), Is.EqualTo(1f));
            Assert.That(RoadMud.ColourFactor(0.5f, MudClass.Dirt), Is.GreaterThan(RoadMud.ColourFactor(1f, MudClass.Dirt)));
        }

        [Test]
        public void WalkersAreSlowerOnDryDirtAndGravel()
        {
            Assert.That(RoadMud.DryWalkFactor(MudClass.Dirt), Is.EqualTo(0.8f));
            Assert.That(RoadMud.DryWalkFactor(MudClass.Gravel), Is.EqualTo(0.9f));
            Assert.That(RoadMud.DryWalkFactor(MudClass.None), Is.EqualTo(1f));
        }

        [Test]
        public void SurfacesMapToTheirMudClassAndOnlyFirmOnesAreStepFree()
        {
            Assert.That(RoadMud.ClassOf(Surface.Dirt), Is.EqualTo(MudClass.Dirt));
            Assert.That(RoadMud.ClassOf(Surface.Gravel), Is.EqualTo(MudClass.Gravel));
            Assert.That(RoadMud.ClassOf(Surface.Asphalt), Is.EqualTo(MudClass.None));
            Assert.That(RoadMud.StepFree(Surface.Pavers), Is.True);
            Assert.That(RoadMud.StepFree(Surface.Asphalt), Is.True);
            Assert.That(RoadMud.StepFree(Surface.Dirt), Is.False);
            Assert.That(RoadMud.StepFree(Surface.Gravel), Is.False);
        }

        [Test]
        public void TheTrailAndTheGravelRouteArePresetsOnTheirSurfaces()
        {
            CrossSection trail = RoadPresets.Get(RoadPresets.Trail);
            Assert.That(trail.TotalWidth, Is.EqualTo(2.4f).Within(1e-5f));
            foreach (LaneSpec lane in trail.Lanes)
            {
                Assert.That(lane.Type, Is.EqualTo(LaneType.Sidewalk));
                Assert.That(lane.Surface, Is.EqualTo(Surface.Dirt));
            }

            CrossSection route = RoadPresets.Get(RoadPresets.GravelRoute);
            Assert.That(route.TotalWidth, Is.EqualTo(3f).Within(1e-5f));
            foreach (LaneSpec lane in route.Lanes)
            {
                Assert.That(lane.Type, Is.EqualTo(LaneType.Biking));
                Assert.That(lane.Surface, Is.EqualTo(Surface.Gravel));
            }
        }

        [Test]
        public void TheLaneEditorWarnsAboutDirtAndGravelPathsOnly()
        {
            Assert.That(LaneStripChoices.SurfaceHint(LaneType.Sidewalk, Surface.Dirt), Does.Contain("step-free"));
            Assert.That(LaneStripChoices.SurfaceHint(LaneType.Biking, Surface.Gravel), Does.Contain("mud"));
            Assert.That(LaneStripChoices.SurfaceHint(LaneType.Driving, Surface.Dirt), Is.EqualTo(LaneStripChoices.SurfaceName(Surface.Dirt)));
            Assert.That(LaneStripChoices.SurfaceHint(LaneType.Sidewalk, Surface.Pavers), Is.EqualTo(LaneStripChoices.SurfaceName(Surface.Pavers)));
        }
    }
}
