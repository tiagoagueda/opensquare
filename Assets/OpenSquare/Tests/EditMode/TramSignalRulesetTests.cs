using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Scripting;
using Unity.Mathematics;
using IntersectionControl = OpenSquare.Core.Roads.Lanes.IntersectionControl;
using SignalMode = OpenSquare.Core.Traffic.SignalMode;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram signals in the game (#1259): the ruleset's <c>tram_signals</c>, and the signals where tram
    /// track leaves the street (a tram stage on call, actuated). The rules themselves are in
    /// TramSignalsTests (Unity-free).
    /// </summary>
    public class TramSignalRulesetTests
    {
        [TearDown]
        public void TearDown() => Rules.Clear();

        static SimClock Clock() => SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6));

        static void ActivateIn(string country, string traffic) =>
            Rules.Activate(Ruleset.FromSource("test", $"return {{ id = 'x', {country} traffic = {{ {traffic} }} }}", "x.lua", Clock()), false);

        [Test]
        public void TheRulesetNamesOneStyleOrRegions()
        {
            ActivateIn(string.Empty, "tram_signals = 'four_lights'");
            Assert.That(TramSignalRules.StyleFor("PT"), Is.EqualTo(TramSignalStyle.FourLights));

            ActivateIn(string.Empty, "tram_signals = { default = 'bars', japan = { style = 'arrows', countries = { 'JP' } } }");
            Assert.That(TramSignalRules.StyleFor("JP"), Is.EqualTo(TramSignalStyle.Arrows));
            Assert.That(TramSignalRules.StyleFor("US"), Is.EqualTo(TramSignalStyle.Bars), "the ruleset's default");

            ActivateIn("country = 'JP',", "tram_signals = { default = 'bars', japan = { style = 'arrows', countries = { 'JP' } } }");
            Assert.That(TramSignalRules.StyleFor("PT"), Is.EqualTo(TramSignalStyle.Arrows), "the ruleset's country before the map's");

            ActivateIn(string.Empty, string.Empty);
            Assert.That(TramSignalRules.StyleFor("US"), Is.EqualTo(TramSignalStyle.BarsNorthAmerica), "none named: the built-in regions");

            Assert.Throws<ScriptException>(() => ActivateIn(string.Empty, "tram_signals = 'semaphores'"), "an unknown style");
            Assert.Throws<ScriptException>(() => ActivateIn(string.Empty,
                "tram_signals = { a = { style = 'bars', countries = { 'JP' } }, b = { style = 'arrows', countries = { 'JP' } } }"), "a country in two regions");
            Assert.Throws<ScriptException>(() => ActivateIn(string.Empty, "tram_signals = { a = { style = 'bars' } }"), "a region needs its countries");
        }

        [Test]
        public void TheShippedRulesetsGiveEachRegionItsHeads()
        {
            using var package = Core.Modding.ModPackage.Open(System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, "Packages", "core.rules"));
            Rules.Activate(Ruleset.Load(package, package.Manifest.Rulesets[0], Clock()), false);
            Assert.That(TramSignalRules.StyleFor("PT"), Is.EqualTo(TramSignalStyle.Bars));
            Assert.That(TramSignalRules.StyleFor("DE"), Is.EqualTo(TramSignalStyle.Bars));
            Assert.That(TramSignalRules.StyleFor("JP"), Is.EqualTo(TramSignalStyle.Arrows));
            Assert.That(TramSignalRules.StyleFor("CA"), Is.EqualTo(TramSignalStyle.BarsNorthAmerica));
            Assert.That(TramSignalRules.StyleFor("RU"), Is.EqualTo(TramSignalStyle.FourLights));
            Assert.That(TramSignalRules.StyleFor("AU"), Is.EqualTo(TramSignalStyle.TLights), "#1297");
        }

        /// <summary>A street with tram track running east–west, and tram track of its own leaving it northwards at the origin.</summary>
        static LaneNetwork TramLeavingTheStreet()
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            float3[] ends = { new float3(200, 0, 0), new float3(-200, 0, 0), new float3(0, 0, 200) };
            string[] sections = { RoadPresets.TramStreet, RoadPresets.TramStreet, RoadPresets.TramTrack };
            for (int i = 0; i < ends.Length; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]), Section = RoadPresets.Get(sections[i]),
                });
            }

            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        [Test]
        public void WhereTramTrackLeavesTheStreetTheTramGetsAStageOnCall()
        {
            LaneNetwork lanes = TramLeavingTheStreet();
            int index = System.Array.FindIndex(lanes.Junctions, j => j.Node == 0);
            NetJunction junction = lanes.Junctions[index];
            Assume.That(Enumerable.Range(junction.MovementStart, junction.MovementCount).Any(m => lanes.Movements[m].Tram && lanes.Movements[m].ToArm != lanes.Movements[m].FromArm),
                "trams turn off the street here");
            Assert.That(junction.Control, Is.EqualTo(IntersectionControl.Signal), "not a level crossing: signals");
            Assert.That(junction.SignalMode, Is.EqualTo(SignalMode.Actuated), "the cars rest on green until a tram calls");
            var stages = Enumerable.Range(junction.StageStart, junction.StageCount).Select(s => lanes.Stages[s]).ToList();
            Assert.That(stages.Any(s => s.OnCall), Is.True, "a tram stage on call");
            Assert.That(stages.Any(s => !s.OnCall), Is.True, "and the cars' stages");

            TrafficNetwork traffic = TrafficNetworkAdapter.Build(lanes).Network;
            SignalPlan plan = traffic.Intersections[index].Signals;
            Assert.That(plan.Stages.Any(s => s.OnCall), Is.True, "the traffic's plan keeps it");
            for (ulong tick = 0; tick < (ulong)plan.CycleTicks * 2; tick += 7)
            {
                Assert.That(plan.Stages[plan.StateAt(tick).stage].OnCall, Is.False, "a fixed cycle leaves it out");
            }
        }
    }
}
