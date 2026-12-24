using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>The journey planner's rows and the ways it draws (issue #717).</summary>
    public class JourneyRowsTests
    {
        static readonly ModeChoiceParams P = new ModeChoiceParams();

        static List<JourneyRow> Rows(TripOptions o) => JourneyRows.Of(o, P, ModeChoice.Choose(o, P, 0.5));

        static JourneyRow Row(List<JourneyRow> rows, TripMode mode) => rows.Single(r => r.Mode == mode);

        [Test]
        public void TheSevenModesAlwaysComeInTheSameOrder()
        {
            var expected = new[] { TripMode.Walk, TripMode.Bike, TripMode.SharedBike, TripMode.Car, TripMode.Taxi, TripMode.PublicTransport, TripMode.ParkAndRide };
            Assert.That(Rows(new TripOptions { Metres = 1000f }).Select(r => r.Mode), Is.EqualTo(expected));
            Assert.That(Rows(new TripOptions { Metres = 50_000f, CarAvailable = true }).Select(r => r.Mode), Is.EqualTo(expected));
        }

        [Test]
        public void SharesAreTheResidentsOwnAndAddUp()
        {
            var o = new TripOptions
            {
                Metres = 2500f, CarAvailable = true, CarSeconds = 400f, Transit = new Journey { InVehicleSeconds = 300f, GeneralisedSeconds = 700f }, FareCents = 150,
                TaxiAvailable = true, TaxiWaitSeconds = 120f, TaxiFareCents = 600, SharedAvailable = true, SharedWalkMetres = 100f, SharedRideSeconds = 700f, SharedFareCents = 100,
                ParkAndRideAvailable = true, ParkAndRideGeneralisedSeconds = 900f, BikeAndRideAvailable = true, BikeAndRideGeneralisedSeconds = 900f,
                RideHailAvailable = true, RideHailWaitSeconds = 200f, RideHailFareCents = 500, CarShareAvailable = true, CarShareWalkMetres = 200f, CarShareFareCents = 300,
            };
            ModeChoiceResult choice = ModeChoice.Choose(o, P, 0.5);
            List<JourneyRow> rows = JourneyRows.Of(o, P, choice);
            Assert.That(rows.Count, Is.EqualTo(10), "bike-and-ride, a ride by app and a shared car too, when they are to be had");
            Assert.That(rows.Sum(r => r.Share), Is.EqualTo(1f).Within(1e-4f));
            foreach (JourneyRow r in rows) Assert.That(r.Share, Is.EqualTo(choice.Probability(r.Mode)));
        }

        [Test]
        public void WhatIsNotToBeHadSaysWhy()
        {
            List<JourneyRow> rows = Rows(new TripOptions { Metres = 1000f, NoOwnBike = true });
            Assert.That(Row(rows, TripMode.Bike).Refusal, Is.EqualTo(JourneyRefusal.NoBike));
            Assert.That(Row(rows, TripMode.Car).Refusal, Is.EqualTo(JourneyRefusal.NoCar));
            Assert.That(Row(rows, TripMode.ParkAndRide).Refusal, Is.EqualTo(JourneyRefusal.NoCar));
            Assert.That(Row(rows, TripMode.PublicTransport).Refusal, Is.EqualTo(JourneyRefusal.NoLine));
            Assert.That(Row(rows, TripMode.Taxi).Refusal, Is.EqualTo(JourneyRefusal.NoneNear));
            foreach (JourneyRow r in rows.Where(r => !r.Available))
            {
                Assert.That(r.Seconds, Is.Zero);
                Assert.That(r.Share, Is.Zero);
            }

            rows = Rows(new TripOptions { Metres = 20_000f, CarAvailable = true });
            Assert.That(Row(rows, TripMode.Walk).Refusal, Is.EqualTo(JourneyRefusal.TooFar));
            Assert.That(Row(rows, TripMode.Bike).Refusal, Is.EqualTo(JourneyRefusal.TooFar));
            Assert.That(Row(rows, TripMode.ParkAndRide).Refusal, Is.EqualTo(JourneyRefusal.NoSite));
            Assert.That(Row(Rows(new TripOptions { Metres = 1000f, NoBikeRoute = true }), TripMode.Bike).Refusal, Is.EqualTo(JourneyRefusal.NoRoute));
        }

        [Test]
        public void WithoutTrafficTheCarIsNotTheTravellersFault()
        {
            var o = new TripOptions { Metres = 1000f };
            List<JourneyRow> rows = JourneyRows.Of(o, P, ModeChoice.Choose(o, P, 0.5), noTraffic: true);
            foreach (TripMode mode in new[] { TripMode.Car, TripMode.Taxi, TripMode.ParkAndRide })
            {
                Assert.That(Row(rows, mode).Refusal, Is.EqualTo(JourneyRefusal.NoTraffic), mode.ToString());
            }

            Assert.That(Row(rows, TripMode.Walk).Available, Is.True);
        }

        [Test]
        public void WithNothingElsePeopleWalkHoweverFar()
        {
            JourneyRow walk = Row(Rows(new TripOptions { Metres = 20_000f }), TripMode.Walk);
            Assert.That(walk.Available, Is.True);
            Assert.That(walk.Share, Is.EqualTo(1f));
        }

        [Test]
        public void TheCarPaysFuelAndChargesAndParks()
        {
            var o = new TripOptions { Metres = 10_000f, NoOwnBike = true, CarAvailable = true, CarSeconds = 600f, CarChargesCents = 250 };
            JourneyRow car = Row(Rows(o), TripMode.Car);
            Assert.That(car.Seconds, Is.EqualTo(600f + P.CarParkMinutes * 60f));
            Assert.That(car.Cents, Is.EqualTo((long)System.Math.Round(ModeChoice.CarCents(o, P))));
            Assert.That(car.Cents, Is.GreaterThan(250));
            Assert.That(JourneyRows.LongestSeconds(Rows(o)), Is.EqualTo(car.Seconds));
        }

        // ---------------- The ways drawn ----------------

        [Test]
        public void KeepingThePathChangesNothingElse()
        {
            RouteNetwork net = ParkAndRideTests.Suburb();
            var q = new RouteQuery(-90f, 0f, 5090f, 0f, RouteModes.Walk | RouteModes.Transit);
            RouteResult plain = net.Find(q, new RouteCosts());
            q.KeepPath = true;
            RouteResult kept = net.Find(q, new RouteCosts());
            Assert.That(plain.PathNodes, Is.Null);
            Assert.That(kept.PathNodes, Is.Not.Null);
            Assert.That(kept.GeneralisedSeconds, Is.EqualTo(plain.GeneralisedSeconds));
            Assert.That(kept.Legs.Select(l => l.Kind), Is.EqualTo(plain.Legs.Select(l => l.Kind)));
        }

        [Test]
        public void ATransitTripIsDrawnFromDoorToDoorWithoutGaps()
        {
            RouteNetwork net = ParkAndRideTests.Suburb();
            RouteResult r = net.Find(new RouteQuery(-90f, 0f, 5090f, 0f, RouteModes.Walk | RouteModes.Transit) { KeepPath = true }, new RouteCosts());
            List<WayPiece> ways = RouteWays.Of(net.Graph, r, -90f, 0f, 5090f, 0f);
            Assert.That(ways.Select(w => w.Kind), Is.EqualTo(new[] { WayKind.Walk, WayKind.Ride, WayKind.Walk }));
            Assert.That(ways[0].Points[0], Is.EqualTo((-90f, 0f)));
            Assert.That(ways[2].Points.Last(), Is.EqualTo((5090f, 0f)));
            for (int i = 1; i < ways.Count; i++) Assert.That(ways[i].Points[0], Is.EqualTo(ways[i - 1].Points.Last()));
            Assert.That(ways[1].Line, Is.EqualTo(3));
            Assert.That(ways[1].BoardAt, Is.EqualTo(0));
            Assert.That(ways[1].AlightAt, Is.EqualTo(1));
            Assert.That(ways[1].Points, Is.EqualTo(new[] { (0f, 50f), (5000f, 50f) }));
        }

        [Test]
        public void ParkAndRideIsDrawnAsADriveThenTheRide()
        {
            RouteNetwork net = ParkAndRideTests.Suburb();
            var sites = new ParkAndRideSites();
            sites.Set(new[] { ParkAndRideTests.CarPark(0f) });
            var planner = new ParkAndRidePlanner { KeepPaths = true };
            ParkAndRideOption trip = planner.Plan(net, sites, ParkAndRideKind.Car, -2950f, 0f, 5000f, 0f, new RouteCosts(), 9f);
            Assert.That(trip.Ok, Is.True);
            List<WayPiece> ways = RouteWays.Of(net.Graph, trip.Route, -2950f, 0f, 5000f, 0f);
            Assert.That(ways[0].Kind, Is.EqualTo(WayKind.Drive));
            Assert.That(ways[0].Points.Count, Is.GreaterThan(20), "along the road's nodes, not straight");
            Assert.That(ways.Count(w => w.Kind == WayKind.Ride), Is.EqualTo(1));
            Assert.That(ways.FindIndex(w => w.Kind == WayKind.Ride), Is.GreaterThan(0));
        }

        // ---------------- The legs on the card ----------------

        [Test]
        public void ATransitTripIsAWalkAWaitARideAndAWalk()
        {
            RouteNetwork net = ParkAndRideTests.Suburb();
            RouteResult r = net.Find(new RouteQuery(-90f, 0f, 5090f, 0f, RouteModes.Walk | RouteModes.Transit), new RouteCosts());
            List<JourneyLeg> legs = JourneyLegs.Of(r);
            Assert.That(legs.Select(l => l.Kind), Is.EqualTo(new[] { JourneyLegKind.Walk, JourneyLegKind.Wait, JourneyLegKind.Ride, JourneyLegKind.Walk }));
            Assert.That(legs.Sum(l => l.Seconds), Is.EqualTo(r.Seconds).Within(1f));
            Assert.That(legs[1].Line, Is.EqualTo(3));
            Assert.That(legs[2].Line, Is.EqualTo(3));
            Assert.That(legs[2].BoardStop, Is.EqualTo(legs[1].BoardStop));
            Assert.That(legs[2].AlightStop, Is.Not.EqualTo(legs[2].BoardStop));
            Assert.That(legs[0].Line, Is.EqualTo(-1));
        }

        [Test]
        public void ParkingIsPartOfTheDriveAndShortStretchesAreLeftOut()
        {
            var r = new RouteResult();
            r.Legs.Add(new RouteLeg { Kind = RouteEdgeKind.Walk, Seconds = 0.4f });
            r.Legs.Add(new RouteLeg { Kind = RouteEdgeKind.Unpark, Seconds = 30f });
            r.Legs.Add(new RouteLeg { Kind = RouteEdgeKind.Drive, Seconds = 200f });
            r.Legs.Add(new RouteLeg { Kind = RouteEdgeKind.Park, Seconds = 60f });
            r.Legs.Add(new RouteLeg { Kind = RouteEdgeKind.Ride, LineId = 4, Seconds = 0.5f });
            r.Legs.Add(new RouteLeg { Kind = RouteEdgeKind.Ride, LineId = 5, Seconds = 90f });
            List<JourneyLeg> legs = JourneyLegs.Of(r);
            Assert.That(legs.Select(l => l.Kind), Is.EqualTo(new[] { JourneyLegKind.Drive, JourneyLegKind.Ride, JourneyLegKind.Ride }), "each ride is its own");
            Assert.That(legs[0].Seconds, Is.EqualTo(290f));
            Assert.That(legs.Select(l => l.Line), Is.EqualTo(new[] { -1, 4, 5 }));
            Assert.That(JourneyLegs.Of(null), Is.Empty);
        }
    }
}
