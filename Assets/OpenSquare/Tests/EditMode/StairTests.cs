using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Outdoor stairs (issue #701): their preset, their pace and where their steps lie.</summary>
    public class StairTests
    {
        static NetworkInput Flight(string preset, float rise)
        {
            var input = new NetworkInput();
            var from = new float3(0f, 0f, 0f);
            var to = new float3(40f, rise, 0f);
            input.Nodes.Add(new NetworkInput.Node { Position = from });
            input.Nodes.Add(new NetworkInput.Node { Position = to });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(from, to), Section = RoadPresets.Get(preset).Clone() });
            input.ShapeJunctions();
            return input;
        }

        [Test]
        public void TheStairsPresetIsForWalkingOnly()
        {
            CrossSection stairs = RoadPresets.Get(RoadPresets.Stairs);
            Assert.That(stairs.IsStairs, Is.True);
            Assert.That(stairs.Clone().IsStairs, Is.True, "a copy keeps its steps");
            Assert.That(RoadPresets.Get(RoadPresets.Footpath).IsStairs, Is.False);

            CrossSection opened = stairs.Clone();
            opened.Lanes.Add(new LaneSpec(LaneType.Biking, LaneDirection.Forward, 1.5f, Surface.Asphalt));
            Assert.That(opened.IsStairs, Is.False, "with a lane for cycles it is a street again");
        }

        [Test]
        public void PeopleClimbStairsSlowlyAndCrossLevelOnesAtTheUsualPace()
        {
            Assert.That(StairRules.PaceOn(40f, 0f), Is.EqualTo(StairRules.WalkSpeed).Within(1e-4f));
            Assert.That(40f / StairRules.PaceOn(40f, 20f), Is.EqualTo(20f / StairRules.ClimbSpeed).Within(0.1f), "the climb sets the time");
            Assert.That(StairRules.ClimbOf(Bezier3.Line(new float3(0, 0, 0), new float3(40, -12, 0))), Is.EqualTo(12f).Within(0.01f), "down counts as up does");

            float PaceOf(string preset, float rise)
            {
                TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(Flight(preset, rise)));
                foreach (Lane lane in built.Network.Lanes)
                {
                    if (lane.Kind == LaneKind.Sidewalk) return lane.SpeedLimit;
                }

                return -1f;
            }

            Assert.That(PaceOf(RoadPresets.Stairs, 20f), Is.EqualTo(0.6f).Within(0.1f));
            Assert.That(PaceOf(RoadPresets.Stairs, 0f), Is.GreaterThan(1f));
            Assert.That(PaceOf(RoadPresets.Footpath, 20f), Is.GreaterThan(PaceOf(RoadPresets.Stairs, 20f)));
        }

        [Test]
        public void StepsRiseEvenlyWithTheGround()
        {
            var ramp = new float[11];
            for (int i = 0; i < ramp.Length; i++) ramp[i] = 5f + i * 0.5f; // 10 m, 5 m up
            (float along, float height)[] treads = StairRules.Treads(ramp, 10f);
            Assert.That(treads[0].along, Is.EqualTo(0f));
            Assert.That(treads[0].height, Is.EqualTo(5f));
            Assert.That(treads.Length, Is.EqualTo(1 + (int)math.round(5f / StairRules.RiserMetres)).Within(1));
            for (int i = 1; i < treads.Length; i++)
            {
                Assert.That(treads[i].height - treads[i - 1].height, Is.EqualTo(StairRules.RiserMetres).Within(1e-3f));
                Assert.That(treads[i].along, Is.GreaterThan(treads[i - 1].along));
                float ground = 5f + treads[i].along * 0.5f;
                Assert.That(math.abs(treads[i].height - ground), Is.LessThan(StairRules.RiserMetres), "the steps keep to the ground");
            }

            Assert.That(StairRules.Treads(new[] { 1f, 1.05f, 1f }, 20f).Length, Is.EqualTo(1), "level ground has none");
            Assert.That(StairRules.Treads(Array.Empty<float>(), 20f), Is.Empty);
            (float along, float height)[] down = StairRules.Treads(new[] { 1f, 0f }, 2f);
            Assert.That(down[down.Length - 1].height, Is.EqualTo(0f).Within(StairRules.RiserMetres));
        }

        [Test]
        public void APresetFileSaysWhichPathsAreStairs()
        {
            List<RoadPresetData> Read(string lanes, List<string> said)
            {
                var roads = new List<RoadPresetData>();
                RoadPresetFile.Parse("test", "[\"a.stairs\"]\nname = \"Steps\"\nclass = \"footway\"\nspeed = 5\nlanes = [" + lanes + "]\nsteps = true\n",
                    roads, new List<RailCrossSection>(), said);
                return roads;
            }

            var errors = new List<string>();
            List<RoadPresetData> read = Read("\"sidewalk both 2 setts\"", errors);
            Assert.That(errors, Is.Empty);
            Assert.That(read[0].Steps, Is.True);
            StringAssert.Contains("steps = true", RoadPresetFile.Write(read));

            Assert.That(Read("\"driving both 3\"", errors), Is.Empty, "cars do not climb steps");
            Assert.That(errors, Is.Not.Empty);
        }
    }
}
