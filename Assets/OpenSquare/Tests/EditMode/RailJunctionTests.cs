using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;
using LaneKind = OpenSquare.Core.Traffic.LaneKind;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;
using TrafficNetworkBuilder = OpenSquare.Core.Traffic.TrafficNetworkBuilder;

namespace OpenSquare.Tests
{
    /// <summary>Railway joins, switches and bends at nodes (#1147, #1154, #1111), and tram turns (#1142).</summary>
    public class RailJunctionTests
    {
        static string Commuter => RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
        static string Metro => RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current);
        static string LightRail => RailPresets.DefaultId(RailKind.LightRail, 2, Electrification.Overhead, RailRules.Current);
        static string HeavyQuad => RailPresets.DefaultId(RailKind.Heavy, 4, Electrification.Overhead, RailRules.Current);

        static float3 At(float degrees) => new float3(math.cos(math.radians(degrees)), 0f, math.sin(math.radians(degrees)));

        /// <summary>Arms from a node at the origin, each <paramref name="length"/> metres, one per (angle in degrees, preset).</summary>
        static NetworkInput Node(float length, params (float degrees, string preset)[] arms)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            for (int i = 0; i < arms.Length; i++)
            {
                float3 end = At(arms[i].degrees) * length;
                input.Nodes.Add(new NetworkInput.Node { Position = end });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, end), Section = RoadPresets.Get(arms[i].preset),
                });
            }

            input.ShapeJunctions();
            return input;
        }

        /// <summary>
        /// Track turns at node 0 from the arm towards <paramref name="from"/> into the arm towards <paramref name="to"/> (degrees):
        /// the lanes' lines within 8° of the arms' (cos 8° = 0.99), so a branch 15° off the line is not taken for the line.
        /// </summary>
        static List<NetTurn> Turns(LaneNetwork n, float from, float to, LaneType type = LaneType.Rail) => n.Turns.Where(t =>
            t.Junction == 0 && n.Lanes[t.From].Type == type && n.Lanes[t.To].Type == type &&
            math.dot(math.normalize(n.Lanes[t.From].Curve.A.xz - n.Lanes[t.From].Curve.D.xz), At(from).xz) > 0.99f &&
            math.dot(math.normalize(n.Lanes[t.To].Curve.D.xz - n.Lanes[t.To].Curve.A.xz), At(to).xz) > 0.99f).ToList();

        [Test]
        public void TrainsRunStraightThroughAJunctionAtLineSpeedAndSlowOnlyForTheBranch()
        {
            // A 15° branch off a straight commuter line, as in the junction grid's cell 0010 (#1147).
            LaneNetwork n = LaneNetworkBuilder.Build(Node(400f, (180f, Commuter), (0f, Commuter), (15f, Commuter)));
            float line = RoadPresets.Get(Commuter).SpeedLimit;
            List<NetTurn> straight = Turns(n, 180f, 0f), branch = Turns(n, 180f, 15f);
            Assert.That(straight, Is.Not.Empty);
            Assert.That(branch, Is.Not.Empty);
            Assert.That(straight.All(t => t.SpeedLimit >= line - 0.01f), Is.True, "straight on at line speed, not the junction's 29 km/h");
            Assert.That(straight.All(t => t.SwitchSize > 0 && !t.Diverging), Is.True, "through the switch's straight road");
            Assert.That(branch.All(t => t.SwitchSize > 0 && t.Diverging), Is.True, "onto the branch by the diverging road");
            Assert.That(branch.All(t => t.SpeedLimit > TrafficNetworkBuilder.DefaultTurnSpeed && t.SpeedLimit < line), Is.True,
                "the branch at the switch's speed: slower than the line, faster than a street corner");
            Assert.That(branch.All(t => t.SpeedLimit <= RailSwitches.DivergingSpeed(t.SwitchSize, RailKind.Commuter) + 0.01f), Is.True);

            // The traffic network keeps those speeds.
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(n).Network;
            Assert.That(traffic.Turns.Where(t => traffic.Lanes[t.FromLane].Kind == LaneKind.Rail).Max(t => t.SpeedLimit), Is.EqualTo(line).Within(0.01f));
        }

        [Test]
        public void TheBranchsSwitchesAreFoundAndDrawnAlongTheirOwnLength()
        {
            // #1147: a 15° branch off a double-track commuter line: a facing switch on one track, a trailing one on the other.
            LaneNetwork n = LaneNetworkBuilder.Build(Node(400f, (180f, Commuter), (0f, Commuter), (15f, Commuter)));
            List<TrackSwitch> switches = TrackSwitches.Find(n).Where(s => n.Turns[s.Diverging].Junction == 0).ToList();
            Assert.That(switches.Count, Is.EqualTo(2), "one switch per track");
            Assert.That(switches.Count(s => s.Facing), Is.EqualTo(1));
            foreach (TrackSwitch s in switches)
            {
                Assert.That(n.Turns[s.Straight].Diverging, Is.False);
                Assert.That(s.Size, Is.EqualTo(n.Turns[s.Diverging].SwitchSize));
                List<System.Numerics.Vector3> straight = TrackSwitches.Road(n, s.Straight, s.Facing), diverging = TrackSwitches.Road(n, s.Diverging, s.Facing);
                Assert.That(SwitchParts.Length(straight), Is.GreaterThan(RailSwitches.Of(s.Size).Value.Length), "the road runs on past the switch's end");
                List<SwitchPart> parts = SwitchParts.Of(s.Size, n.Lanes[n.Turns[s.Diverging].From].GaugeMm, straight, diverging);
                Assert.That(parts.Count(p => p.Kind == SwitchPartKind.Frog), Is.EqualTo(1));
                Assert.That(parts.Count(p => p.Kind == SwitchPartKind.Blade), Is.GreaterThanOrEqualTo(2));
            }
        }

        [Test]
        public void ThePlayersSwitchSizeIsLaidAndABadOneIsRefused()
        {
            // #1147: a 15° branch off a commuter line. The game lays the line's switch, with room for its curve, so the branch
            // is taken at its speed; the player may lay a shorter one instead.
            byte line = RailSwitches.ForLine(RailKind.Commuter, RoadPresets.Get(Commuter).SpeedLimit);
            LaneNetwork plain = LaneNetworkBuilder.Build(Node(1500f, (180f, Commuter), (0f, Commuter), (15f, Commuter)));
            List<NetTurn> game = Turns(plain, 180f, 15f).Where(t => t.Diverging).ToList();
            Assert.That(game, Is.Not.Empty);
            Assert.That(game.All(t => t.SwitchSize == line), Is.True, "the line's own switch: its junction has room for its curve");
            Assert.That(game.All(t => t.SpeedLimit >= RailSwitches.DivergingSpeed(line, RailKind.Commuter) - 0.5f), Is.True, "taken at the switch's speed");

            byte wanted = (byte)(System.Array.FindIndex(RailSwitches.Sizes, s => s.Name == "1:9") + 1);
            NetworkInput input = Node(1500f, (180f, Commuter), (0f, Commuter), (15f, Commuter));
            input.Nodes[0].Junction = new JunctionInput { Settings = new JunctionSettings { OffsetMs = -1, SwitchSize = wanted } };
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            List<NetTurn> branch = Turns(n, 180f, 15f).Where(t => t.Diverging).ToList();
            Assert.That(branch, Is.Not.Empty);
            Assert.That(branch.All(t => t.SwitchSize == wanted), Is.True, "the player's size");
            Assert.That(branch.All(t => t.SpeedLimit <= RailSwitches.DivergingSpeed(wanted, RailKind.Commuter) + 0.01f), Is.True, "and its speed");

            // A size from a hostile command or a broken save is dropped; a tram switch is never laid on a railway.
            Assert.That(new JunctionSettings { SwitchSize = 200 }.Clamped().SwitchSize, Is.EqualTo(0));
            Assert.That(new JunctionSettings { SwitchSize = 1 }.Clamped().SwitchSize, Is.EqualTo(0), "R25 is a tram switch");
            Assert.That(new JunctionSettings { SwitchSize = wanted }.Clamped().SwitchSize, Is.EqualTo(wanted));
            Assert.That(new JunctionSettings { OffsetMs = -1, SwitchSize = wanted }.IsAuto, Is.False, "kept in the save");
        }

        [Test]
        public void APlainJointBetweenTwoPiecesInLineIsTakenAtLineSpeedWithNoSwitch()
        {
            LaneNetwork n = LaneNetworkBuilder.Build(Node(300f, (180f, Commuter), (0f, Commuter)));
            List<NetTurn> through = Turns(n, 180f, 0f).Concat(Turns(n, 0f, 180f)).ToList();
            Assert.That(through.Count, Is.EqualTo(2), "one each way");
            Assert.That(through.All(t => t.SwitchSize == 0 && t.SpeedLimit >= RoadPresets.Get(Commuter).SpeedLimit - 0.01f), Is.True);
        }

        [Test]
        public void EachTrackOfAFourTrackLineRunsOnIntoItsOwnTrack()
        {
            CrossSection quad = RoadPresets.Get(HeavyQuad);
            Assume.That(quad, Is.Not.Null);
            Assume.That(quad.Lanes.Count(l => l.Type == LaneType.Rail), Is.EqualTo(4));

            // A slight bend between two pieces of a four-track line: no crossover between the tracks running the same way (#1147).
            LaneNetwork n = LaneNetworkBuilder.Build(Node(400f, (180f, HeavyQuad), (3f, HeavyQuad)));
            List<NetTurn> rail = n.Turns.Where(t => t.Junction == 0 && n.Lanes[t.From].Type == LaneType.Rail).ToList();
            Assert.That(rail.Count, Is.EqualTo(4), "four tracks, four joins");
            Assert.That(rail.Select(t => t.From).Distinct().Count(), Is.EqualTo(4));
            Assert.That(rail.Select(t => t.To).Distinct().Count(), Is.EqualTo(4));
            Assert.That(rail.All(t => t.SwitchSize == 0), Is.True, "no switch where nobody laid one");
        }

        [Test]
        public void ABendSharperThanASwitchIsEasedIntoACurveNotCutInTwo()
        {
            // A metro bending 70° at a node (#1154): built joined, on a curve of the metro's least radius, not two buffer stops.
            float least = RailRules.Current.MinCurveRadius(RailKind.Metro, 0f);
            LaneNetwork n = LaneNetworkBuilder.Build(Node(600f, (180f, Metro), (70f, Metro)));
            List<NetTurn> bend = Turns(n, 180f, 70f).Concat(Turns(n, 70f, 180f)).ToList();
            Assert.That(bend.Count, Is.EqualTo(2), "both tracks joined");
            foreach (NetTurn t in bend)
            {
                Assert.That(RailSections.MinRadius(t.Curve), Is.GreaterThan(least * 0.9f), "a curve, not a kink at the node");
                Assert.That(t.SpeedLimit, Is.EqualTo(RailRules.Current.CurveSpeed(RailKind.Metro, least)).Within(1.5f), "taken at the curve's speed");
            }
        }

        [Test]
        public void ABendWithLittleRoomIsStillJoinedAndTakenSlowly()
        {
            // Short arms: the bend is eased as far as they allow, never left cut.
            LaneNetwork n = LaneNetworkBuilder.Build(Node(80f, (180f, Metro), (60f, Metro)));
            List<NetTurn> bend = Turns(n, 180f, 60f);
            Assert.That(bend, Is.Not.Empty);
            Assert.That(bend.All(t => t.SpeedLimit > 0f && t.SpeedLimit < RoadPresets.Get(Metro).SpeedLimit), Is.True);
        }

        [Test]
        public void ABranchAtExactlyThirtyDegreesJoinsLikeOneJustUnder()
        {
            // #1154: float noise no longer decides between joined and buffer stops at 30°.
            foreach (float angle in new[] { 29.9f, 30f, 30.2f })
            {
                LaneNetwork n = LaneNetworkBuilder.Build(Node(150f, (180f, Commuter), (0f, Commuter), (angle, Commuter)));
                Assert.That(Turns(n, 180f, angle), Is.Not.Empty, $"branch at {angle}°");
            }
        }

        [Test]
        public void ASquareBranchCurvesOffWhereTheJunctionHasRoom()
        {
            // Long arms: a T junction's branch leaves by a switch and a curve of the line's least radius.
            float least = RailRules.Current.MinCurveRadius(RailKind.Commuter, 0f);
            LaneNetwork n = LaneNetworkBuilder.Build(Node(1000f, (180f, Commuter), (0f, Commuter), (90f, Commuter)));
            List<NetTurn> branch = Turns(n, 180f, 90f);
            Assert.That(branch, Is.Not.Empty);
            Assert.That(branch.All(t => RailSections.MinRadius(t.Curve) > least * 0.9f), Is.True);
        }

        [Test]
        public void TramTrackRunsOnIntoLightRailTrackForTrams()
        {
            // #1111: a tram line leaving the street for light-rail track on its own formation is one line, for trams only.
            LaneNetwork n = LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramTrack), (0f, LightRail)));
            List<NetTurn> joins = n.Turns.Where(t => t.Junction == 0 &&
                (n.Lanes[t.From].Type == LaneType.LightRail && n.Lanes[t.To].Type == LaneType.Rail ||
                 n.Lanes[t.From].Type == LaneType.Rail && n.Lanes[t.To].Type == LaneType.LightRail)).ToList();
            Assert.That(joins.Count(t => n.Lanes[t.From].Type == LaneType.LightRail), Is.GreaterThanOrEqualTo(1), "from the tram track onto the light rail");
            Assert.That(joins.Count(t => n.Lanes[t.From].Type == LaneType.Rail), Is.GreaterThanOrEqualTo(1), "and back");
            Assert.That(joins.All(t => t.Allowed == VehicleMask.Tram), Is.True, "for trams");

            // Trams may run along the light-rail track, trains still keep off the tram track.
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(n).Network;
            var rail = traffic.Lanes.Where(l => l.Kind == LaneKind.Rail).ToList();
            var tram = traffic.Lanes.Where(l => l.Kind == LaneKind.Tram).ToList();
            Assert.That(rail, Is.Not.Empty);
            Assert.That(rail.All(l => TrafficNetwork.Allows(l, Core.Traffic.TravelMode.Tram)), Is.True);
            Assert.That(tram.Any(l => TrafficNetwork.Allows(l, Core.Traffic.TravelMode.Train)), Is.False);
            Assert.That(traffic.Turns.Any(t => traffic.Lanes[t.FromLane].Kind == LaneKind.Tram && traffic.Lanes[t.ToLane].Kind == LaneKind.Rail &&
                                              traffic.Allows(t, Core.Traffic.TravelMode.Tram)), Is.True, "a tram's way on");

            // A commuter line joins tram track only where the tram track ends at it, for tram-trains (#1263):
            // where a tram line crosses it, the two keep apart.
            LaneNetwork apart = LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramTrack), (0f, RoadPresets.TramTrack), (90f, Commuter), (270f, Commuter)));
            Assert.That(apart.Turns.Any(t => t.Junction == 0 && apart.Lanes[t.From].Type.IsTrack() && apart.Lanes[t.From].Type != apart.Lanes[t.To].Type), Is.False);
            LaneNetwork runOn = LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramTrack), (0f, Commuter)));
            List<NetTurn> mainLine = runOn.Turns.Where(t => t.Junction == 0 && runOn.Lanes[t.From].Type.IsTrack() && runOn.Lanes[t.From].Type != runOn.Lanes[t.To].Type).ToList();
            Assert.That(mainLine, Is.Not.Empty, "the tram track ends at the commuter line: a tram-train runs on");
            Assert.That(mainLine.All(t => t.Allowed == VehicleMask.Tram), Is.True, "for trams (the tram-trains' lane filter keeps plain trams off)");
        }

        [Test]
        public void TheJunctionCardListsTheTramTurnsAndWhySomeAreLeftOut()
        {
            // #1142: the 5°/55°/300° tram cell: the hairpin between 5° and 55° is left out as too sharp, the rest are joined.
            LaneNetwork n = LaneNetworkBuilder.Build(Node(200f, (5f, RoadPresets.TramTrack), (55f, RoadPresets.TramTrack), (300f, RoadPresets.TramTrack)));
            List<TramJunctionTurn> turns = TramJunctionTurns.At(n, 0);
            Assert.That(turns.Count, Is.EqualTo(6), "each arm into each other arm");
            foreach (TramJunctionTurn t in turns)
            {
                bool hairpin = (t.FromSegment == 0 && t.ToSegment == 1) || (t.FromSegment == 1 && t.ToSegment == 0);
                Assert.That(t.Gap, Is.EqualTo(hairpin ? TramTurnGap.TooSharp : TramTurnGap.None), $"{t.FromSegment} to {t.ToSegment}, {t.Degrees}°");
            }

            // No tram here: nothing to list.
            Assert.That(TramJunctionTurns.At(LaneNetworkBuilder.Build(Node(200f, (180f, Commuter), (0f, Commuter), (15f, Commuter))), 0), Is.Empty);
        }

        [Test]
        public void TramsTurnStreetCornersButNotHairpins()
        {
            // #1142: tram track on grass, arms at 5°, 55° and 300° (grid cell 0010): no turn between the 5° and 55° arms.
            LaneNetwork n = LaneNetworkBuilder.Build(Node(200f, (5f, RoadPresets.TramTrack), (55f, RoadPresets.TramTrack), (300f, RoadPresets.TramTrack)));
            Assert.That(Turns(n, 5f, 55f, LaneType.LightRail), Is.Empty, "a 130° hairpin");
            Assert.That(Turns(n, 55f, 5f, LaneType.LightRail), Is.Empty);
            Assert.That(n.Turns.Any(t => t.Junction == 0 && t.Type == TurnType.UTurn && n.Lanes[t.From].Type == LaneType.LightRail), Is.False,
                "no tram U-turn at a junction");

            // A city corner keeps its tram turns.
            LaneNetwork corner = LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramStreet), (0f, RoadPresets.TramStreet), (90f, RoadPresets.TramStreet)));
            Assert.That(Turns(corner, 180f, 90f, LaneType.LightRail), Is.Not.Empty, "a 90° corner");
            Assert.That(Turns(corner, 0f, 90f, LaneType.LightRail), Is.Not.Empty);
        }

        [Test]
        public void ATramCornerIsOneCurveSizedByRadiusItsArmsCutBack()
        {
            // #1258: a street corner of tram street. The #1257 grid measured 7.6 m here (the junction's room): now the
            // curve is as large as the kerb corner allows, never below the track's tightest street curve.
            LaneNetwork n = LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramStreet), (90f, RoadPresets.TramStreet)));
            List<NetTurn> corner = Turns(n, 180f, 90f, LaneType.LightRail).Concat(Turns(n, 90f, 180f, LaneType.LightRail)).ToList();
            Assert.That(corner, Is.Not.Empty, "trams turn the corner");
            int gauge = n.Lanes[corner[0].From].GaugeMm;
            float least = corner.Min(t => RailSections.MinRadius(t.Curve, 16));
            Assert.That(least, Is.GreaterThanOrEqualTo(TramCurves.MinRadius(gauge) * 0.97f), "no tighter than the track's tightest street curve");
            Assert.That(least, Is.LessThanOrEqualTo(TramCurves.MaxCornerRadius * 1.05f));
            Assert.That(corner.All(t => t.SpeedLimit > 0f && t.SpeedLimit < RoadPresets.Get(RoadPresets.TramStreet).SpeedLimit), Is.True,
                "taken at its curve's speed, below the street's");

            // The arms are cut back to where the curve begins: the cars' lanes stop that far back too.
            float tangent = RailBends.TangentLength(90f, TramCurves.MinRadius(gauge)) * 0.9f;
            foreach (NetLane lane in n.Lanes.Where(l => l.Type == LaneType.Driving))
            {
                float3 end = lane.ToJunction == 0 ? lane.Curve.D : lane.Curve.A;
                Assert.That(math.length(end.xz), Is.GreaterThan(tangent), "a car's stop line stands back from the tram's curve");
            }

            // The junction card lists the turn with its curve.
            Assert.That(TramJunctionTurns.At(LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramStreet), (0f, RoadPresets.TramStreet), (90f, RoadPresets.TramStreet))), 0)
                .Where(t => t.Joined && t.Degrees > 45f).All(t => t.Radius >= TramCurves.MinRadius(gauge) * 0.97f && !float.IsInfinity(t.Radius)), Is.True);
        }

        [Test]
        public void TramStreetsMeetingLaySwitchesFlatCrossingsAndAWye()
        {
            // #1258: a T of tram streets is a wye: every way between the three arms is laid, each tram lane that splits
            // passes a switch on its arm. A crossroads of two tram streets: the tracks cross on the flat.
            LaneNetwork wye = LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramStreet), (0f, RoadPresets.TramStreet), (90f, RoadPresets.TramStreet)));
            foreach ((float a, float b) in new[] { (180f, 0f), (0f, 180f), (180f, 90f), (90f, 180f), (0f, 90f), (90f, 0f) })
            {
                Assert.That(Turns(wye, a, b, LaneType.LightRail), Is.Not.Empty, $"{a} to {b}");
            }

            Assert.That(wye.Turns.Any(t => t.Junction == 0 && wye.Lanes[t.From].Type == LaneType.LightRail && t.SwitchSize > 0), Is.True, "switches");
            Assert.That(wye.Turns.Any(t => t.Junction == 0 && wye.Lanes[t.From].Type == LaneType.LightRail && t.Diverging), Is.True, "the turn by the diverging road");

            LaneNetwork cross = LaneNetworkBuilder.Build(Node(200f, (180f, RoadPresets.TramStreet), (0f, RoadPresets.TramStreet), (90f, RoadPresets.TramStreet), (270f, RoadPresets.TramStreet)));
            List<NetTurn> eastWest = Turns(cross, 180f, 0f, LaneType.LightRail), northSouth = Turns(cross, 90f, 270f, LaneType.LightRail);
            Assert.That(eastWest, Is.Not.Empty);
            Assert.That(northSouth, Is.Not.Empty);
            int ew = System.Array.FindIndex(cross.Turns, t => t.Key == eastWest[0].Key && t.Junction == 0);
            var northSouthKeys = new HashSet<ulong>(northSouth.Select(t => t.Key));
            Assert.That(cross.ConflictsOf(ew).Any(k => northSouthKeys.Contains(cross.Turns[k].Key)), Is.True, "the tracks cross: a flat crossing");
        }

        [Test]
        public void AnImportedDoubleTrackLineOfSeveralPiecesIsOneNetworkForTrains()
        {
            // #1111: pieces end to end with the small kinks of an OSM way, each meeting the next at a two-arm node.
            var input = new NetworkInput();
            var points = new[] { new float3(0, 0, 0), new float3(120, 0, 4), new float3(250, 0, 3), new float3(380, 0, 12), new float3(500, 0, 14) };
            foreach (float3 p in points) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i + 1 < points.Length; i++)
            {
                // Pieces drawn either way round, as OSM ways are.
                bool reversed = i % 2 == 1;
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = reversed ? i + 1 : i, End = reversed ? i : i + 1,
                    Curve = reversed ? Bezier3.Line(points[i + 1], points[i]) : Bezier3.Line(points[i], points[i + 1]), Section = RoadPresets.Get(Commuter),
                });
            }

            input.ShapeJunctions();
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            NetLane[] rail = n.Lanes.Where(l => l.Type == LaneType.Rail).ToArray();
            Assert.That(rail.Length, Is.EqualTo(8));
            foreach (NetLane lane in n.Lanes.Where(l => l.Type == LaneType.Rail && l.ToJunction != 0 && l.ToJunction != points.Length - 1))
            {
                Assert.That(lane.TurnCount, Is.EqualTo(1), $"lane {lane.Index} of piece {lane.Segment} runs on into the next piece");
            }

            // As the audit counts it: with trains changing ends, the whole line is one part.
            var index = new Dictionary<int, int>();
            var segment = new List<int>();
            var ahead = new List<bool>();
            for (int i = 0; i < n.Lanes.Length; i++)
            {
                if (n.Lanes[i].Type != LaneType.Rail) continue;
                index[i] = segment.Count;
                segment.Add(n.Lanes[i].Segment);
                ahead.Add(n.Lanes[i].Direction != LaneDirection.Backward);
            }

            var from = new List<int>();
            var to = new List<int>();
            foreach (NetTurn t in n.Turns)
            {
                if (index.TryGetValue(t.From, out int a) && index.TryGetValue(t.To, out int b))
                {
                    from.Add(a);
                    to.Add(b);
                }
            }

            new DirectedGraph(segment.Count, from, to).StronglyConnected(out int oneWayParts);
            Assert.That(oneWayParts, Is.EqualTo(8), "without changing ends every one-way piece is its own part");
            TrackReversals.Add(segment, ahead, from, to);
            new DirectedGraph(segment.Count, from, to).StronglyConnected(out int parts);
            Assert.That(parts, Is.EqualTo(1), "one network");
        }
    }
}
