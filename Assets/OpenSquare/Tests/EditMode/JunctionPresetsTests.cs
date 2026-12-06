using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using RoadControl = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Tests
{
    /// <summary>Ready junction designs placed in one action (issue #727). Plain .NET.</summary>
    public class JunctionPresetsTests
    {
        static List<ArmSettings> Arms(int count, ArmSettings arm) => Enumerable.Repeat(arm, count).ToList();

        [Test]
        public void ThereAreLightsAPriorityJunctionAndAMiniRoundabout()
        {
            Assert.That(JunctionPresets.All.Select(p => p.Kind), Is.EqualTo(new[]
            {
                JunctionPresetKind.TrafficLights, JunctionPresetKind.PriorityJunction, JunctionPresetKind.MiniRoundabout,
            }));
            foreach (JunctionPreset preset in JunctionPresets.All)
            {
                Assert.That(preset.Name, Is.Not.Empty);
                Assert.That(preset.Gain, Is.Not.Empty, "every tile says what it does for the traffic");
                Assert.That(preset.Icon, Is.Not.Empty);
                Assert.That(JunctionPresets.Of(preset.Kind), Is.SameAs(preset));
            }

            Assert.That(JunctionPresets.Of(JunctionPresetKind.MiniRoundabout).Rebuilds, Is.True);
            Assert.That(JunctionPresets.Of(JunctionPresetKind.MiniRoundabout).Roundabout, Is.EqualTo(RoundaboutSize.Compact));
        }

        [Test]
        public void EveryPresetNeedsARealJunction()
        {
            foreach (JunctionPreset preset in JunctionPresets.All)
            {
                Assert.That(JunctionPresets.Fits(preset, 2), Is.False, preset.Kind.ToString());
                Assert.That(JunctionPresets.Fits(preset, 3), Is.True, preset.Kind.ToString());
                Assert.That(JunctionPresets.Fits(preset, 4), Is.True, preset.Kind.ToString());
            }

            Assert.That(JunctionPresets.Fits(null, 4), Is.False);
        }

        [Test]
        public void TrafficLightsSenseTheTrafficAndKeepTheTransitPriority()
        {
            JunctionPreset lights = JunctionPresets.Of(JunctionPresetKind.TrafficLights);
            var now = JunctionSettings.Of(RoadControl.Priority);
            now.TransitPriority = TransitPrioritySetting.Trams;
            now.GreenMs = 40_000;
            JunctionSettings set = JunctionPresets.Settings(lights, now);
            Assert.That(set.Override, Is.True);
            Assert.That(set.Control, Is.EqualTo(RoadControl.Signal));
            Assert.That(set.Mode, Is.EqualTo(SignalMode.Actuated));
            Assert.That(set.TransitPriority, Is.EqualTo(TransitPrioritySetting.Trams));
            Assert.That(set.GreenMs, Is.EqualTo(0), "the game's timings for a fresh design");
            Assert.That(set.OffsetMs, Is.LessThan(0));
        }

        [Test]
        public void EveryRoadGetsTheCrossingAndTheGameChoosesTheMainRoad()
        {
            JunctionPreset priority = JunctionPresets.Of(JunctionPresetKind.PriorityJunction);
            var now = new ArmSettings { OverrideRule = true, Rule = ApproachRule.Stop, Crossing = CrossingRule.None, TurnOnRed = TurnOnRedSign.Forbidden };
            ArmSettings arm = JunctionPresets.Arm(priority, now);
            Assert.That(arm.OverrideRule, Is.False);
            Assert.That(arm.Crossing, Is.EqualTo(CrossingRule.Marked));
            Assert.That(arm.TurnOnRed, Is.EqualTo(TurnOnRedSign.Forbidden), "a sign the player put up stays");
        }

        [Test]
        public void ThePresetInForceIsLit()
        {
            foreach (JunctionPreset preset in JunctionPresets.All.Where(p => !p.Rebuilds))
            {
                JunctionSettings set = JunctionPresets.Settings(preset, JunctionSettings.Auto);
                List<ArmSettings> arms = Arms(4, JunctionPresets.Arm(preset, default));
                Assert.That(JunctionPresets.InForce(preset.Control, set, arms), Is.SameAs(preset), preset.Kind.ToString());
            }

            JunctionPreset lights = JunctionPresets.Of(JunctionPresetKind.TrafficLights);
            JunctionSettings fixedTime = JunctionPresets.Settings(lights, JunctionSettings.Auto);
            fixedTime.Mode = SignalMode.FixedTime;
            Assert.That(JunctionPresets.InForce(RoadControl.Signal, fixedTime, Arms(4, JunctionPresets.Arm(lights, default))), Is.Null,
                "lights on fixed time are not the preset");

            JunctionSettings set2 = JunctionPresets.Settings(lights, JunctionSettings.Auto);
            List<ArmSettings> one = Arms(3, JunctionPresets.Arm(lights, default));
            one[1] = new ArmSettings { Crossing = CrossingRule.None };
            Assert.That(JunctionPresets.InForce(RoadControl.Signal, set2, one), Is.Null, "a road without its crossing");

            Assert.That(JunctionPresets.InForce(RoadControl.Priority, JunctionSettings.Auto, Arms(3, default)), Is.Null, "the game's own choice");
            Assert.That(JunctionPresets.InForce(RoadControl.Roundabout, JunctionSettings.Of(RoadControl.Roundabout), Arms(3, default)), Is.Null,
                "a roundabout's ring has no presets");
        }
    }
}
