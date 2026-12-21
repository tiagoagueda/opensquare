using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// No U-turn at a dead end of a motorway or a trunk road, nor of their slip roads (#1238): at Sacavem the map's edge cut
    /// the Vasco da Gama Bridge's two-way motorway deck, and 297 routes turned round at its end. Every other road keeps one.
    /// </summary>
    [TestFixture]
    public class NoTurningRoundTests
    {
        /// <summary>One road 100 m long: both its ends are dead ends.</summary>
        static LaneNetwork Road(CrossSection section)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(100f, 0f, 0f) });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(float3.zero, new float3(100f, 0f, 0f)), Section = section });
            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        static int UTurns(LaneNetwork network)
        {
            int count = 0;
            foreach (NetJunction j in network.Junctions)
            {
                for (int t = j.TurnStart; t < j.TurnStart + j.TurnCount; t++)
                {
                    if (network.Turns[t].Type == TurnType.UTurn) count++;
                }
            }

            return count;
        }

        static IEnumerable<CrossSection> TwoWay(RoadClass roadClass) =>
            RoadPresets.BuiltIn().Where(s => s.Class == roadClass && s.Lanes.Any(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward)
                && s.Lanes.Any(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Backward));

        [Test]
        public void AStreetsDeadEndKeepsItsUTurn()
        {
            Assert.That(UTurns(Road(RoadPresets.Get(RoadPresets.LocalStreet))), Is.GreaterThan(0));
            Assert.That(LaneNetworkBuilder.NoTurningRound(RoadClass.Local), Is.False);
            Assert.That(LaneNetworkBuilder.NoTurningRound(RoadClass.Rural), Is.False);
        }

        [Test]
        public void AMotorwaysDeadEndHasNone()
        {
            Assert.That(UTurns(Road(RoadPresets.Get(RoadPresets.Motorway))), Is.Zero);
            Assert.That(UTurns(Road(RoadPresets.Get(RoadPresets.MotorwayViaduct))), Is.Zero, "the deck a landmark bridge carries");
        }

        [Test]
        public void ATrunkRoadsDeadEndHasNoneNorASlipRoads()
        {
            CrossSection trunk = RoadPresets.Get(RoadPresets.TrunkRoad);
            Assert.That(UTurns(Road(trunk)), Is.Zero);
            CrossSection link = trunk.Clone();
            link.Link = true;
            Assert.That(UTurns(Road(link)), Is.Zero, "a trunk_link");
        }

        [Test]
        public void TheAuditsMapOfOsmsRoadsTurnsRoundOnlyWhereTheGameDoes()
        {
            // As the game's lanes: the yardstick of the route pass must not expect a turn the game no longer makes.
            foreach (bool motorway in new[] { false, true })
            {
                var g = new OsmRoadGraph();
                g.Add(0f, 0f, 100f, 0f, true, true, false, noTurningRound: motorway);
                int a = g.Nearest(0f, 0f, 2f), b = g.Nearest(100f, 0f, 2f);
                int back = Enumerable.Range(0, g.EdgeCount).Single(e => g.EdgeFrom(e) == b && g.EdgeTo(e) == a);
                Assert.That(g.Search(a)[back] >= 0, Is.EqualTo(!motorway), motorway ? "a motorway's dead end: none" : "a street's dead end turns round");
            }
        }

        [Test]
        public void EveryTwoWayPresetOfOtherClassesKeepsItsUTurn()
        {
            foreach (RoadClass c in new[] { RoadClass.Local, RoadClass.Collector, RoadClass.Arterial, RoadClass.Rural })
            {
                foreach (CrossSection s in TwoWay(c)) Assert.That(UTurns(Road(s.Clone())), Is.GreaterThan(0), s.Id);
            }
        }
    }
}
