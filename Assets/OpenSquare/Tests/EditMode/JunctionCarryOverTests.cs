using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>What a junction keeps of a road that is split further along (#1626), on plain lists. Plain .NET.</summary>
    public class JunctionCarryOverTests
    {
        static readonly Entity Road = At(1), Left = At(2), Right = At(3), Other = At(4), Third = At(5);
        const byte Any = JunctionLaneRule.AnyLane;

        // A two-way street: pavement, a lane back, a lane forward, a middle lane both ways use, pavement.
        static readonly LaneDirection[] Street =
        {
            LaneDirection.Both, LaneDirection.Backward, LaneDirection.Forward, LaneDirection.Both, LaneDirection.Both,
        };

        static Entity At(int index) => new Entity { Index = index, Version = 1 };

        static SplitRoad StartHere => new SplitRoad { Road = Road, AtStart = Left };
        static SplitRoad EndHere => new SplitRoad { Road = Road, AtEnd = Right };
        static SplitRoad Loop => new SplitRoad { Road = Road, AtStart = Left, AtEnd = Right, Lanes = Street };

        static JunctionLaneRule Rule(Entity from, byte fromLane, Entity to, byte toLane, LaneRuleKind kind = LaneRuleKind.Connect, VehicleMask vehicles = VehicleMask.None) =>
            new JunctionLaneRule { FromSegment = from, FromLane = fromLane, ToSegment = to, ToLane = toLane, Kind = kind, Vehicles = vehicles };

        static JunctionLaneRule Ban(Entity from, Entity to, VehicleMask vehicles = VehicleMask.None) => Rule(from, Any, to, Any, LaneRuleKind.Disconnect, vehicles);

        static List<JunctionLaneRule> Rules(in SplitRoad split, params JunctionLaneRule[] rules)
        {
            var list = new List<JunctionLaneRule>(rules);
            Assert.That(JunctionCarryOver.LaneRules(list, split), Is.True);
            return list;
        }

        [Test]
        public void EachEndsArmSettingsGoToThePieceThere()
        {
            var set = new ArmSettings { OverrideRule = true, Rule = ApproachRule.Stop, Crossing = CrossingRule.Marked, TurnOnRed = TurnOnRedSign.Allowed, StopBack = 5 };
            var kept = new ArmSettings { Crossing = CrossingRule.None };
            foreach ((SplitRoad split, Entity piece) in new[] { (StartHere, Left), (EndHere, Right) })
            {
                var arms = new List<JunctionArmSetting>
                {
                    new JunctionArmSetting { Segment = Other, Arm = kept },
                    new JunctionArmSetting { Segment = Road, Arm = set },
                };
                Assert.That(JunctionCarryOver.Arms(arms, split), Is.True);
                Assert.That(arms.Count, Is.EqualTo(2));
                Assert.That(arms[0].Segment, Is.EqualTo(Other));
                Assert.That(arms[0].Arm.Equals(kept), Is.True);
                Assert.That(arms[1].Segment, Is.EqualTo(piece));
                Assert.That(arms[1].Arm.Equals(set), Is.True);
            }
        }

        [Test]
        public void LaneConnectionsAndTurnBansKeepTheirLanesOrderAndVehicles()
        {
            JunctionLaneRule untouched = Ban(Other, Third), anyRoad = Ban(Entity.Null, Third);
            foreach ((SplitRoad split, Entity piece) in new[] { (StartHere, Left), (EndHere, Right) })
            {
                List<JunctionLaneRule> rules = Rules(split, Ban(Road, Other, VehicleMask.Lorry), untouched, Rule(Road, 2, Third, 4), anyRoad,
                    Rule(Other, 3, Road, 1), Ban(Road, Road));
                Assert.That(rules, Is.EqualTo(new[]
                {
                    Ban(piece, Other, VehicleMask.Lorry), untouched, Rule(piece, 2, Third, 4), anyRoad, Rule(Other, 3, piece, 1), Ban(piece, piece),
                }));
            }
        }

        [Test]
        public void SignalMovementsKeepTheirStages()
        {
            foreach ((SplitRoad split, Entity piece) in new[] { (StartHere, Left), (EndHere, Right) })
            {
                var movements = new List<JunctionStageMovement>
                {
                    new JunctionStageMovement { Stage = 0, From = Road, To = Other, Yield = true, Traffic = StageTraffic.Trams },
                    new JunctionStageMovement { Stage = 0, From = Other, To = Third },
                    new JunctionStageMovement { Stage = 1, From = Third, To = Road },
                    new JunctionStageMovement { Stage = 2, From = Road, To = Road, Crossing = true },
                };
                Assert.That(JunctionCarryOver.StageMovements(movements, split), Is.True);
                Assert.That(movements, Is.EqualTo(new[]
                {
                    new JunctionStageMovement { Stage = 0, From = piece, To = Other, Yield = true, Traffic = StageTraffic.Trams },
                    new JunctionStageMovement { Stage = 0, From = Other, To = Third },
                    new JunctionStageMovement { Stage = 1, From = Third, To = piece },
                    new JunctionStageMovement { Stage = 2, From = piece, To = piece, Crossing = true },
                }));
            }
        }

        [Test]
        public void ALoopsLaneRulesGoToThePieceTheirLaneIsOn()
        {
            // Lane 2 runs with the road: it comes in at the road's end (Right) and goes out at its start (Left). Lane 1 the other way.
            Assert.That(Rules(Loop, Rule(Road, 2, Other, 1), Rule(Road, 1, Other, 1), Rule(Other, 2, Road, 2), Rule(Other, 2, Road, 1)), Is.EqualTo(new[]
            {
                Rule(Right, 2, Other, 1), Rule(Left, 1, Other, 1), Rule(Other, 2, Left, 2), Rule(Other, 2, Right, 1),
            }));

            // Round the loop again, and turning back where it comes in.
            Assert.That(Rules(Loop, Rule(Road, 2, Road, 2), Rule(Road, 2, Road, 1)), Is.EqualTo(new[] { Rule(Right, 2, Left, 2), Rule(Right, 2, Right, 1) }));
        }

        [Test]
        public void ALoopsWholeRoadSettingsGoToBothPieces()
        {
            JunctionLaneRule after = Ban(Other, Third);
            Assert.That(Rules(Loop, Ban(Road, Other), after), Is.EqualTo(new[] { Ban(Left, Other), Ban(Right, Other), after }));
            Assert.That(Rules(Loop, Ban(Road, Road)), Is.EqualTo(new[] { Ban(Left, Left), Ban(Left, Right), Ban(Right, Left), Ban(Right, Right) }));
            Assert.That(Rules(Loop, Rule(Road, 3, Other, 1)), Is.EqualTo(new[] { Rule(Left, 3, Other, 1), Rule(Right, 3, Other, 1) }), "a lane used both ways");

            var arms = new List<JunctionArmSetting> { new JunctionArmSetting { Segment = Road, Arm = new ArmSettings { StopBack = 3 } }, new JunctionArmSetting { Segment = Other } };
            Assert.That(JunctionCarryOver.Arms(arms, Loop), Is.True);
            Assert.That(arms.ConvertAll(a => a.Segment), Is.EqualTo(new[] { Left, Right, Other }));
            Assert.That(arms.ConvertAll(a => (int)a.Arm.StopBack), Is.EqualTo(new[] { 3, 3, 0 }));

            var movements = new List<JunctionStageMovement>
            {
                new JunctionStageMovement { Stage = 1, From = Road, To = Road, Crossing = true },
                new JunctionStageMovement { Stage = 2, From = Other, To = Road },
            };
            Assert.That(JunctionCarryOver.StageMovements(movements, Loop), Is.True);
            Assert.That(movements, Is.EqualTo(new[]
            {
                new JunctionStageMovement { Stage = 1, From = Left, To = Left, Crossing = true },
                new JunctionStageMovement { Stage = 1, From = Right, To = Right, Crossing = true },
                new JunctionStageMovement { Stage = 2, From = Other, To = Left },
                new JunctionStageMovement { Stage = 2, From = Other, To = Right },
            }));
        }

        [Test]
        public void ALoopCutToOnePieceKeepsOnlyTheRulesOfItsLanesThere()
        {
            var start = new SplitRoad { Road = Road, AtStart = Left, Lanes = Street };
            Assert.That(Rules(start, Rule(Road, 2, Other, 1), Rule(Road, 1, Other, 1), Ban(Road, Other)), Is.EqualTo(new[] { Rule(Left, 1, Other, 1), Ban(Left, Other) }));
        }

        [Test]
        public void ALoopNeverMakesMoreRulesThanAJunctionKeeps()
        {
            var rules = new List<JunctionLaneRule>();
            for (int i = 0; i < LaneConnections.MaxRules - 1; i++) rules.Add(Rule(Other, (byte)i, Third, 0));
            rules.Insert(0, Ban(Road, Other));
            rules[1] = Ban(Road, Third);
            Assert.That(rules.Count, Is.EqualTo(LaneConnections.MaxRules));
            rules.RemoveAt(rules.Count - 1);
            Assert.That(JunctionCarryOver.LaneRules(rules, Loop), Is.True);
            Assert.That(rules.Count, Is.EqualTo(LaneConnections.MaxRules));
            Assert.That(rules.GetRange(0, 3), Is.EqualTo(new[] { Ban(Left, Other), Ban(Right, Other), Ban(Left, Third) }));
            Assert.That(rules.Exists(r => r.FromSegment == Road), Is.False);
        }

        [Test]
        public void NothingChangesWhereTheRoadHasNoSettingOrNoPiece()
        {
            var rules = new List<JunctionLaneRule> { Ban(Other, Third) };
            Assert.That(JunctionCarryOver.LaneRules(rules, StartHere), Is.False);
            rules.Add(Ban(Road, Third));
            Assert.That(JunctionCarryOver.LaneRules(rules, new SplitRoad { Road = Road }), Is.False);
            Assert.That(rules, Is.EqualTo(new[] { Ban(Other, Third), Ban(Road, Third) }));
            Assert.That(JunctionCarryOver.Arms(new List<JunctionArmSetting>(), StartHere), Is.False);
            Assert.That(JunctionCarryOver.StageMovements(new List<JunctionStageMovement>(), EndHere), Is.False);
        }
    }
}
