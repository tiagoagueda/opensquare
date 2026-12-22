using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;
using RoadControl = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lanes built with the junctions of the build before kept (issue #1081, <see cref="JunctionCache"/>):
    /// the same network as built from nothing, whatever was edited, and only the junctions an edit
    /// touched worked out again.
    /// </summary>
    public class JunctionCacheTests
    {
        static NetworkInput Grid(int side, string preset, TrafficSide trafficSide = TrafficSide.Right, float bend = 0f)
        {
            var input = new NetworkInput { Side = trafficSide, TramSide = trafficSide };
            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    input.Nodes.Add(new NetworkInput.Node { Position = new float3(x * 100f + (z % 2) * bend, 0f, z * 100f) });
                }
            }

            ulong key = 1;
            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    if (x + 1 < side) Road(input, key++, x * side + z, (x + 1) * side + z, preset, bend);
                    if (z + 1 < side) Road(input, key++, x * side + z, x * side + z + 1, preset, bend);
                }
            }

            input.ShapeJunctions();
            return input;
        }

        static void Road(NetworkInput input, ulong key, int a, int b, string preset, float bend = 0f)
        {
            float3 from = input.Nodes[a].Position, to = input.Nodes[b].Position;
            input.Segments.Add(new NetworkInput.Segment
            {
                Key = key,
                Start = a,
                End = b,
                Curve = bend == 0f ? Bezier3.Line(from, to) : Bezier3.FromQuadratic(from, (from + to) * 0.5f + new float3(bend * 0.3f, 0f, -bend * 0.2f), to),
                Section = RoadPresets.Get(preset),
            });
        }

        /// <summary>Junctions shaped again, as the road code does after each edit.</summary>
        static void Reshape(NetworkInput input)
        {
            input.Segments.Sort((a, b) => a.Key.CompareTo(b.Key)); // the game's order: the order roads were made in
            foreach (NetworkInput.Segment segment in input.Segments)
            {
                segment.StartTrim = 0f;
                segment.EndTrim = 0f;
            }

            input.ShapeJunctions();
        }

        /// <summary>Every array of the two networks, element by element.</summary>
        static void AssertSame(LaneNetwork expected, LaneNetwork actual, string what)
        {
            Assert.That(actual.RoadVersion, Is.EqualTo(expected.RoadVersion), what);
            Assert.That(actual.Side, Is.EqualTo(expected.Side), what);
            foreach (FieldInfo field in typeof(LaneNetwork).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!(field.GetValue(expected) is Array a))
                {
                    continue;
                }

                var b = (Array)field.GetValue(actual);
                Assert.That(b.Length, Is.EqualTo(a.Length), $"{what}: {field.Name} count");
                for (int i = 0; i < a.Length; i++)
                {
                    Assert.That(b.GetValue(i), Is.EqualTo(a.GetValue(i)), $"{what}: {field.Name}[{i}]");
                }
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void RandomEditsBuildTheSameLanesAsBuildingFromNothing()
        {
            IReadOnlyList<string> presets = RoadPresets.Ids;
            int reused = 0;
            for (int seed = 1; seed <= 12; seed++)
            {
                var random = new System.Random(seed);
                string preset = seed % 3 == 0 ? presets[random.Next(presets.Count)] : RoadPresets.Avenue;
                NetworkInput input = Grid(4, preset, seed % 4 == 0 ? TrafficSide.Left : TrafficSide.Right, seed % 2 == 0 ? 17f : 0f);
                foreach (NetworkInput.Node node in input.Nodes)
                {
                    if (random.Next(5) == 0)
                    {
                        node.Junction = new JunctionInput { Settings = JunctionSettings.Of(RoadControl.Signal) };
                    }
                }

                var cache = new JunctionCache();
                ulong next = 5000;
                for (int step = 0; step < 12; step++)
                {
                    int edit = random.Next(5);
                    if (edit == 0 && input.Segments.Count > 2)
                    {
                        input.Segments.RemoveAt(random.Next(input.Segments.Count)); // a road taken away
                    }
                    else if (edit == 1)
                    {
                        // A road out to a new node.
                        int from = random.Next(input.Nodes.Count);
                        input.Nodes.Add(new NetworkInput.Node { Position = input.Nodes[from].Position + new float3(random.Next(-80, 80), 0f, random.Next(-80, 80)) });
                        Road(input, next++, from, input.Nodes.Count - 1, presets[random.Next(presets.Count)]);
                    }
                    else if (edit == 2 && input.Nodes.Count > 3)
                    {
                        // A node and its roads taken away: the nodes after it are numbered one lower.
                        int gone = random.Next(input.Nodes.Count);
                        input.Segments.RemoveAll(s => s.Start == gone || s.End == gone);
                        input.Nodes.RemoveAt(gone);
                        foreach (NetworkInput.Segment s in input.Segments)
                        {
                            if (s.Start > gone) s.Start--;
                            if (s.End > gone) s.End--;
                        }
                    }
                    else if (edit == 3 && input.Segments.Count > 0)
                    {
                        input.Segments[random.Next(input.Segments.Count)].Section = RoadPresets.Get(presets[random.Next(presets.Count)]); // a road rebuilt as another
                    }
                    else
                    {
                        int a = random.Next(input.Nodes.Count), b = random.Next(input.Nodes.Count);
                        if (a != b)
                        {
                            Road(input, next++, a, b, preset); // a road between two nodes there
                        }
                    }

                    Reshape(input);
                    LaneNetwork fresh = LaneNetworkBuilder.Build(input);
                    LaneNetwork kept = LaneNetworkBuilder.Build(input, cache);
                    AssertSame(fresh, kept, $"seed {seed}, edit {step}");
                    reused += cache.Reused;
                }
            }

            Assert.That(reused, Is.GreaterThan(100), "most junctions are kept from one edit to the next");
        }

        [Test]
        public void AnEditAtTheEdgeBuildsOnlyTheJunctionsNearIt()
        {
            NetworkInput input = Grid(6, RoadPresets.Avenue);
            var cache = new JunctionCache();
            LaneNetworkBuilder.Build(input, cache);
            Assert.That(cache.Built, Is.EqualTo(36));
            Assert.That(cache.Count, Is.EqualTo(36));

            input.Nodes.Add(new NetworkInput.Node { Position = input.Nodes[35].Position + new float3(100f, 0f, 0f) });
            Road(input, 9999, 35, 36, RoadPresets.Avenue);
            Reshape(input);
            LaneNetwork kept = LaneNetworkBuilder.Build(input, cache);
            AssertSame(LaneNetworkBuilder.Build(input), kept, "a road added at a corner");
            Assert.That(cache.Built, Is.LessThanOrEqualTo(5), "the corner, the new end, and the corner's neighbours whose lanes changed");
            Assert.That(cache.Reused, Is.EqualTo(37 - cache.Built));

            // The same network again: nothing to build.
            LaneNetworkBuilder.Build(input, cache);
            Assert.That(cache.Built, Is.EqualTo(0));
            Assert.That(cache.Count, Is.EqualTo(37), "only the last build's junctions are kept");
        }

        /// <summary>A crossroads with the player's stages and lane rules, its roads numbered after another road's.</summary>
        static NetworkInput PlayersCrossroads(bool roadBefore, bool ruleElsewhere)
        {
            var input = new NetworkInput();
            int offset = roadBefore ? 1 : 0;
            if (roadBefore)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(500f, 0f, 500f) });
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(600f, 0f, 500f) });
                Road(input, 1, 0, 1, RoadPresets.LocalStreet);
            }

            int centre = input.Nodes.Count;
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            float3[] ends = { new float3(100, 0, 0), new float3(0, 0, 100), new float3(-100, 0, 0), new float3(0, 0, -100) };
            for (int i = 0; i < 4; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = ends[i] });
                Road(input, (ulong)(10 + i), centre, input.Nodes.Count - 1, RoadPresets.Avenue);
            }

            var stage = new SignalStageInput { GreenMs = 20_000 };
            stage.Movements.Add(new StageMovementInput { FromSegment = offset + 0, ToSegment = offset + 2 });
            stage.Movements.Add(new StageMovementInput { FromSegment = offset + 2, ToSegment = offset + 0 });
            var settings = new JunctionInput
            {
                Settings = JunctionSettings.Of(RoadControl.Signal),
                Stages = new List<SignalStageInput> { stage },
                LaneRules = new List<LaneRule> { LaneRule.Disconnect(offset + 1, LaneRule.Any, offset + 0, LaneRule.Any) },
            };
            settings.Arms[offset + 3] = new ArmSettings { Crossing = CrossingRule.Unmarked };
            if (ruleElsewhere && roadBefore)
            {
                settings.LaneRules.Add(LaneRule.Disconnect(0, LaneRule.Any, offset + 0, LaneRule.Any));
            }

            input.Nodes[centre].Junction = settings;
            input.ShapeJunctions();
            return input;
        }

        [Test]
        public void AJunctionWithThePlayersSettingsIsKeptWhenItsRoadsAreNumberedAgain()
        {
            var cache = new JunctionCache();
            LaneNetworkBuilder.Build(PlayersCrossroads(false, false), cache);

            // Another road made before them: every segment and node of the crossroads numbered one or two higher.
            NetworkInput input = PlayersCrossroads(true, false);
            LaneNetwork kept = LaneNetworkBuilder.Build(input, cache);
            AssertSame(LaneNetworkBuilder.Build(input), kept, "the crossroads numbered again");
            Assert.That(cache.Reused, Is.EqualTo(5), "the crossroads and its four ends");
            Assert.That(kept.Junctions[2].PlayerStages, Is.True);
        }

        [Test]
        public void ARuleNamingAnotherRoadIsNotKeptButBuildsTheSame()
        {
            var cache = new JunctionCache();
            NetworkInput input = PlayersCrossroads(true, true);
            LaneNetworkBuilder.Build(input, cache);
            LaneNetwork again = LaneNetworkBuilder.Build(input, cache);
            AssertSame(LaneNetworkBuilder.Build(input), again, "a rule naming a road that does not meet the junction");
            Assert.That(cache.Built, Is.EqualTo(1), "the crossroads is worked out each time");
        }

        [Test]
        public void TheKeyComparesEveryFieldOfALaneAndAStrip()
        {
            // A field added to NetLane or LaneSpec must be added to the junction key (LaneNetworkBuilder.Cache.cs) and counted there.
            Assert.That(typeof(NetLane).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Length,
                Is.EqualTo(LaneNetworkBuilder.KeyedLaneFields));
            Assert.That(typeof(LaneSpec).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Length,
                Is.EqualTo(LaneNetworkBuilder.KeyedSpecFields));
        }
    }
}
