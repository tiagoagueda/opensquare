using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn street stops whose street's traffic goes over to the other side (#1729): the stop goes with the traffic it
    /// serves, to the same place on the other side, and back again. Free of Unity's engine.
    /// </summary>
    public class StreetStopTurnTests
    {
        static TrafficSides Sides(TrafficSide road, TrafficSide tram) => new TrafficSides { Road = road, HeavyRail = road, LightRail = tram, Tram = tram, Metro = road };

        static readonly TrafficSides Right = Sides(TrafficSide.Right, TrafficSide.Right), Left = Sides(TrafficSide.Left, TrafficSide.Left);

        /// <summary>A stop drawn on the right half of a street, with the way its vehicles run.</summary>
        static StreetStopFit Drawn(CrossSection section, TrafficSides sides, StreetStopServes serves, out int runs)
        {
            var site = new StreetStopSite { Section = section, Road = sides.Road, Tram = sides.Tram, Length = 300f };
            StreetStopPlan plan = StreetStopPlan.Check(site, new StreetStopRequest { Serves = serves, From = 100f, To = 140f, Across = section.HalfWidth });
            Assert.That(plan.Strip, Is.GreaterThanOrEqualTo(0), plan.Reason);
            runs = plan.Runs;
            return new StreetStopFit
            {
                Layout = plan.Layout, Serves = plan.Serves, Side = plan.Side, HoldSignal = plan.HoldSignal, Strip = plan.Strip, ParkingStrip = plan.ParkingStrip,
                Across = plan.Across, PlatformWidth = plan.PlatformWidth, RaisedRoadWidth = plan.RaisedRoadWidth,
            };
        }

        [TestCase(RoadPresets.LocalStreet, StreetStopServes.Buses)]
        [TestCase(RoadPresets.TramStreet, StreetStopServes.Trams)]
        [TestCase(RoadPresets.TramAvenue, StreetStopServes.Trams)]
        public void AStopGoesToTheOtherKerbWithItsTraffic(string preset, StreetStopServes serves)
        {
            CrossSection was = RoadPresets.Get(preset), becomes = was.Mirrored();
            StreetStopFit stop = Drawn(was, Right, serves, out int runs), first = stop;
            Assert.That(StreetStopPlan.Turned(was, Right, becomes, Left, ref stop, out bool moves), Is.True);
            Assert.That(moves, Is.True);
            Assert.That(stop.Side, Is.EqualTo(-first.Side));
            Assert.That(stop.Across, Is.EqualTo(-first.Across).Within(1e-4f));
            Assert.That(stop.PlatformWidth, Is.EqualTo(first.PlatformWidth).Within(1e-4f));
            Assert.That(becomes.Lanes[stop.Strip].Type, Is.EqualTo(was.Lanes[first.Strip].Type));
            Assert.That(StreetStopPlan.RunsOf(becomes, stop.Strip, Left.Road, Left.Tram), Is.EqualTo(runs), "its vehicles come by the way they did");

            Assert.That(StreetStopPlan.Turned(becomes, Left, was, Right, ref stop, out _), Is.True);
            Assert.That((stop.Side, stop.Strip, stop.ParkingStrip), Is.EqualTo((first.Side, first.Strip, first.ParkingStrip)), "and back");
            Assert.That(stop.Across, Is.EqualTo(first.Across).Within(1e-4f));
        }

        [Test]
        public void ATramStopStaysWhereOnlyTheRoadChanges()
        {
            // Trams kept left in a street that kept right; now both keep left: the tracks run as they did.
            TrafficSides was = Sides(TrafficSide.Right, TrafficSide.Left);
            CrossSection before = RoadPresets.Get(RoadPresets.TramStreet), after = before.Mirrored();
            StreetStopFit stop = Drawn(before, was, StreetStopServes.Trams, out int runs), first = stop;
            Assert.That(StreetStopPlan.Turned(before, was, after, Left, ref stop, out bool moves), Is.True);
            Assert.That(moves, Is.False);
            Assert.That(stop.Side, Is.EqualTo(first.Side));
            Assert.That(stop.Across, Is.EqualTo(first.Across).Within(1e-4f));
            Assert.That(StreetStopPlan.RunsOf(after, stop.Strip, Left.Road, Left.Tram), Is.EqualTo(runs));
        }

        [Test]
        public void ATramStopGoesAcrossWhereOnlyTheTramsChange()
        {
            TrafficSides was = Sides(TrafficSide.Left, TrafficSide.Right);
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet).Mirrored();
            StreetStopFit stop = Drawn(street, was, StreetStopServes.Trams, out int runs), first = stop;
            Assert.That(StreetStopPlan.Turned(street, was, street, Left, ref stop, out bool moves), Is.True);
            Assert.That(moves, Is.True);
            Assert.That(stop.Side, Is.EqualTo(-first.Side));
            Assert.That(StreetStopPlan.RunsOf(street, stop.Strip, Left.Road, Left.Tram), Is.EqualTo(runs));
        }
    }
}
