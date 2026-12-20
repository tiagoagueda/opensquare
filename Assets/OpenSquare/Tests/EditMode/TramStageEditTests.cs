using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Trams' movements in a player's signal stages, apart from the cars' going the same way (#1296). Unity-free.</summary>
    public class TramStageEditTests
    {
        /// <summary>A crossroads of two streets with tram track in them, its signals with the player's stages. Segment 0 east, 1 north, 2 west, 3 south.</summary>
        static LaneNetwork Crossroads(params SignalStageInput[] stages)
        {
            var settings = new JunctionInput { Settings = JunctionSettings.Of(IntersectionControl.Signal) };
            if (stages.Length > 0) settings.Stages = stages.ToList();
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero, Junction = settings });
            float3[] ends = { new float3(150, 0, 0), new float3(0, 0, 150), new float3(-150, 0, 0), new float3(0, 0, -150) };
            for (int i = 0; i < 4; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]),
                    Section = RoadPresets.Get(RoadPresets.TramAvenue),
                });
            }

            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        static SignalStageInput Stage(params (int from, int to, StageTraffic traffic)[] movements)
        {
            var stage = new SignalStageInput();
            foreach ((int from, int to, StageTraffic traffic) in movements)
            {
                stage.Movements.Add(new StageMovementInput { FromSegment = from, ToSegment = to, Traffic = traffic });
            }

            return stage;
        }

        /// <summary>The bit of the cars' or the trams' movement from one segment to another.</summary>
        static ulong Bit(LaneNetwork network, int from, int to, bool tram)
        {
            NetJunction j = network.Junctions[0];
            for (int m = 0; m < j.MovementCount; m++)
            {
                NetMovement movement = network.Movements[j.MovementStart + m];
                if (!movement.Type.IsCrossing() && movement.Tram == tram && network.Arms[j.ArmStart + movement.FromArm].Segment == from &&
                    network.Arms[j.ArmStart + movement.ToArm].Segment == to)
                {
                    return 1ul << m;
                }
            }

            Assert.Fail($"no movement from {from} to {to} (tram: {tram})");
            return 0;
        }

        static ulong Mask(LaneNetwork network, int stage)
        {
            SignalStage s = network.Stages[network.Junctions[0].StageStart + stage];
            return s.ProtectedMask | s.YieldMask;
        }

        [Test]
        public void ATramStageOfThePlayersOwnLetsOnlyTramsGoAndRunsOnCall()
        {
            LaneNetwork n = Crossroads(
                Stage((0, 2, StageTraffic.Others), (2, 0, StageTraffic.Others)),
                Stage((1, 3, StageTraffic.All), (3, 1, StageTraffic.All)),
                Stage((0, 2, StageTraffic.Trams), (2, 0, StageTraffic.Trams)));
            NetJunction j = n.Junctions[0];
            Assert.That(j.PlayerStages, Is.True);
            Assert.That(j.StageCount, Is.EqualTo(3));
            ulong cars = Bit(n, 0, 2, false), trams = Bit(n, 0, 2, true);

            Assert.That(Mask(n, 0) & cars, Is.EqualTo(cars));
            Assert.That(Mask(n, 0) & trams, Is.Zero, "the cars' stage keeps the trams out");
            Assert.That(Mask(n, 1) & Bit(n, 1, 3, true), Is.Not.Zero, "a movement that names nobody lets both go, as before");
            Assert.That(Mask(n, 1) & Bit(n, 1, 3, false), Is.Not.Zero);
            Assert.That(Mask(n, 2), Is.EqualTo(trams | Bit(n, 2, 0, true)), "the trams' stage, theirs only");
            Assert.That(Enumerable.Range(0, 3).Select(s => n.Stages[j.StageStart + s].OnCall), Is.EqualTo(new[] { false, false, true }));
        }

        [Test]
        public void AMovementNamedForTrafficThatDoesNotGoThereIsLeftOut()
        {
            // Trams go straight on and turn at a tram crossroads; a crossroads without track has none to name.
            var settings = new JunctionInput { Settings = JunctionSettings.Of(IntersectionControl.Signal), Stages = new List<SignalStageInput> { Stage((0, 1, StageTraffic.Trams)), Stage((0, 1, StageTraffic.Others)) } };
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero, Junction = settings });
            float3[] ends = { new float3(100, 0, 0), new float3(-100, 0, 0), new float3(0, 0, 100) };
            for (int i = 0; i < 3; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]), Section = RoadPresets.Get(RoadPresets.LocalStreet),
                });
            }

            input.ShapeJunctions();
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            Assert.That(n.Junctions[0].PlayerStages, Is.True);
            Assert.That(n.Junctions[0].StageCount, Is.EqualTo(1), "the trams' stage is empty, the cars' is not");
        }

        [Test]
        public void TheGamesPlanNamedMovementByMovementGivesTheSameStages()
        {
            LaneNetwork game = Crossroads();
            NetJunction j = game.Junctions[0];
            var stages = new List<SignalStageInput>();
            for (int s = 0; s < j.StageCount; s++)
            {
                SignalStage stage = game.Stages[j.StageStart + s];
                var input = new SignalStageInput { GreenMs = stage.GreenMs };
                for (int m = 0; m < j.MovementCount; m++)
                {
                    if (((stage.ProtectedMask | stage.YieldMask) & (1ul << m)) == 0) continue;
                    NetMovement movement = game.Movements[j.MovementStart + m];
                    input.Movements.Add(new StageMovementInput
                    {
                        FromSegment = game.Arms[j.ArmStart + movement.FromArm].Segment, ToSegment = game.Arms[j.ArmStart + movement.ToArm].Segment,
                        Crossing = movement.Type.IsCrossing(), Yield = (stage.ProtectedMask & (1ul << m)) == 0,
                        Traffic = StageTraffics.NameOf(movement.Tram, StageTraffics.TwinOf(game.Movements, j.MovementStart, j.MovementCount, m) >= 0),
                    });
                }

                stages.Add(input);
            }

            LaneNetwork player = Crossroads(stages.ToArray());
            NetJunction p = player.Junctions[0];
            Assert.That(p.StageCount, Is.EqualTo(j.StageCount));
            for (int s = 0; s < j.StageCount; s++)
            {
                SignalStage a = game.Stages[j.StageStart + s], b = player.Stages[p.StageStart + s];
                Assert.That((b.ProtectedMask, b.YieldMask, b.OnCall), Is.EqualTo((a.ProtectedMask, a.YieldMask, a.OnCall)), $"stage {s}");
            }
        }

        [Test]
        public void AnOldPlanShowsCarsAndTramsApart()
        {
            Assert.That(StageTraffics.Shown(StageTraffic.All, cars: true, trams: true), Is.EqualTo(new[] { StageTraffic.Others, StageTraffic.Trams }));
            Assert.That(StageTraffics.Shown(StageTraffic.All, cars: true, trams: false), Is.EqualTo(new[] { StageTraffic.All }));
            Assert.That(StageTraffics.Shown(StageTraffic.All, cars: false, trams: true), Is.EqualTo(new[] { StageTraffic.Trams }));
            Assert.That(StageTraffics.Shown(StageTraffic.Others, cars: true, trams: true), Is.EqualTo(new[] { StageTraffic.Others }));
            Assert.That(StageTraffics.Shown(StageTraffic.Others, cars: true, trams: false), Is.EqualTo(new[] { StageTraffic.All }), "the track is gone: named as the chip is");
            Assert.That(StageTraffics.Shown(StageTraffic.Trams, cars: true, trams: true), Is.EqualTo(new[] { StageTraffic.Trams }));
            Assert.That(StageTraffics.Known(7), Is.EqualTo(StageTraffic.All));
        }
    }
}
