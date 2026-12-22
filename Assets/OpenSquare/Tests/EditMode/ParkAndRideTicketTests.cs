using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>The park-and-ride ticket (issue #720): one price for the parking and the rides out and back, off by default.</summary>
    public class ParkAndRideTicketTests
    {
        static FareRules Fares(long ticketCents) => new FareRules { ParkAndRideTicketCents = ticketCents };

        [Test]
        public void OffByDefaultSoEachIsPaidAsBefore()
        {
            Assert.That(new FareRules().ParkAndRideTicketCents, Is.EqualTo(0), "no ticket unless the fares sell one");
            ParkAndRideSite site = ParkAndRideTests.CarPark(0f, fee: 100);
            ParkAndRideTicketQuote q = ParkAndRideTicket.Quote(new FareRules(), site, 900, 180, 180);
            Assert.That(q.Ticket, Is.False);
            Assert.That(q.ChoiceFareCents, Is.EqualTo(180), "mode choice sees the fare out, as before");
            Assert.That(q.ChoiceFeeCents, Is.EqualTo(900));
            Assert.That(q.PriceCents + q.ParkingShareCents + q.FareShareCents, Is.EqualTo(0));
        }

        [Test]
        public void SoldOnlyAtMunicipalCarParks()
        {
            FareRules fares = Fares(500);
            ParkAndRideSite municipal = ParkAndRideTests.CarPark(0f, fee: 100);
            ParkAndRideSite privately = ParkAndRideTests.CarPark(0f, fee: 100);
            privately.Municipal = false;
            var racks = new ParkAndRideSite { Kind = ParkAndRideKind.Bike, Key = 1, Capacity = 40, Municipal = true };
            Assert.That(ParkAndRideTicket.OfferedAt(fares, municipal));
            Assert.That(ParkAndRideTicket.OfferedAt(fares, privately), Is.False, "a private car park sets its own price");
            Assert.That(ParkAndRideTicket.OfferedAt(fares, racks), Is.False, "bike racks are free");
            Assert.That(ParkAndRideTicket.OfferedAt(fares, null), Is.False);
            Assert.That(ParkAndRideTicket.OfferedAt(null, municipal), Is.False);
            Assert.That(ParkAndRideTicket.Quote(fares, privately, 900, 180, 180).Ticket, Is.False);
        }

        [Test]
        public void BoughtOnlyWhenCheaperThanEachOnItsOwn()
        {
            ParkAndRideSite site = ParkAndRideTests.CarPark(0f, fee: 100);

            // 9 € parking and two 1.80 € fares: 12.60 € apart.
            ParkAndRideTicketQuote q = ParkAndRideTicket.Quote(Fares(1_000), site, 900, 180, 180);
            Assert.That(q.Ticket);
            Assert.That(q.PriceCents, Is.EqualTo(1_000));
            Assert.That(q.ParkingShareCents, Is.EqualTo(900), "the car park's own fee is the parking share");
            Assert.That(q.FareShareCents, Is.EqualTo(100));
            Assert.That(q.ParkingShareCents + q.FareShareCents, Is.EqualTo(q.PriceCents), "booked once, in two shares");
            Assert.That(q.ChoiceFareCents, Is.EqualTo(820), "the ticket less the ride back it pays for");
            Assert.That(q.ChoiceFeeCents, Is.EqualTo(0));

            Assert.That(ParkAndRideTicket.Quote(Fares(1_260), site, 900, 180, 180).Ticket, Is.False, "no cheaper: paid apart");
            Assert.That(ParkAndRideTicket.Quote(Fares(5_000), site, 900, 180, 180).Ticket, Is.False);

            // Cheaper than the parking alone: all of it is the parking share.
            q = ParkAndRideTicket.Quote(Fares(500), site, 900, 180, 180);
            Assert.That(q.ParkingShareCents, Is.EqualTo(500));
            Assert.That(q.FareShareCents, Is.EqualTo(0));
            Assert.That(q.ChoiceFareCents, Is.EqualTo(320));

            // A pass holder's fares are a 44th of the pass: the ticket is worth less to them.
            Assert.That(ParkAndRideTicket.Quote(Fares(1_000), site, 900, 90, 90).Ticket, Is.True);
            Assert.That(ParkAndRideTicket.Quote(Fares(1_100), site, 900, 90, 90).Ticket, Is.False);

            // A free car park: only when dearer than the two fares is it left alone.
            Assert.That(ParkAndRideTicket.Quote(Fares(300), site, 0, 180, 180).Ticket);
            Assert.That(ParkAndRideTicket.Quote(Fares(400), site, 0, 180, 180).Ticket, Is.False);

            // A ticket cheaper than the ride back: mode choice never sees a negative fare.
            q = ParkAndRideTicket.Quote(Fares(100), site, 0, 180, 180);
            Assert.That(q.ChoiceFareCents, Is.EqualTo(0));
        }

        [Test]
        public void TheTicketTakesTheFeeOutOfTheRoute()
        {
            RouteNetwork net = ParkAndRideTests.Suburb();
            var costs = new RouteCosts { ValueOfTimeCentsPerHour = 1000 };
            ParkAndRideOption free = new ParkAndRidePlanner().Plan(net, ParkAndRideTests.SitesOf(ParkAndRideTests.CarPark(0f)), ParkAndRideKind.Car, -3000, 0, 5000, 0, costs, 9f);
            ParkAndRideOption paid = new ParkAndRidePlanner().Plan(net, ParkAndRideTests.SitesOf(ParkAndRideTests.CarPark(0f, fee: 100)), ParkAndRideKind.Car, -3000, 0, 5000, 0, costs, 9f);
            Assert.That(free.Ok && paid.Ok);
            Assert.That(ParkAndRideTicket.WithoutFee(paid.GeneralisedSeconds, paid.FeeCents, costs), Is.EqualTo(free.GeneralisedSeconds).Within(0.5f),
                "with the ticket the parking is in its price, not the route's");
            Assert.That(ParkAndRideTicket.WithoutFee(paid.GeneralisedSeconds, 0, costs), Is.EqualTo(paid.GeneralisedSeconds));
            Assert.That(ParkAndRideTicket.WithoutFee(100f, 1_000_000, costs), Is.EqualTo(0f), "never below 0");
        }

        [Test]
        public void ACheaperTicketDrawsMoreParkAndRide()
        {
            var p = new ModeChoiceParams();
            ParkAndRideSite site = ParkAndRideTests.CarPark(0f, fee: 100);
            var costs = new RouteCosts { ValueOfTimeCentsPerHour = p.ValueOfTimeCentsPerHour };
            const float routeSeconds = 1500f;
            float withFee = routeSeconds + 900 * costs.CentsToSeconds;
            TripOptions Options(FareRules fares)
            {
                ParkAndRideTicketQuote q = ParkAndRideTicket.Quote(fares, site, 900, 180, 180);
                return new TripOptions
                {
                    Metres = 8000f,
                    CarAvailable = true,
                    CarSeconds = 1500f,
                    NoOwnBike = true,
                    ParkAndRideAvailable = true,
                    ParkAndRideGeneralisedSeconds = q.Ticket ? ParkAndRideTicket.WithoutFee(withFee, 900, costs) : withFee,
                    ParkAndRideFareCents = q.ChoiceFareCents,
                };
            }

            ModeChoiceResult apart = ModeChoice.Choose(Options(new FareRules()), p, 0.5);
            ModeChoiceResult ticket = ModeChoice.Choose(Options(Fares(600)), p, 0.5);
            ModeChoiceResult dear = ModeChoice.Choose(Options(Fares(2_000)), p, 0.5);
            Assert.That(ticket.PParkAndRide, Is.GreaterThan(apart.PParkAndRide));
            Assert.That(dear.PParkAndRide, Is.EqualTo(apart.PParkAndRide), "a ticket nobody buys changes nothing");
        }

        [Test]
        public void TheTicketCarriesThroughTheFareRules()
        {
            FareRules ruleset = Fares(750);
            Assert.That(ruleset.Clone().ParkAndRideTicketCents, Is.EqualTo(750));
            var player = new FarePolicy { Custom = true, SingleCents = 120, MonthlyPassCents = 3_000 };
            Assert.That(player.ParkAndRideTicketCents, Is.EqualTo(FarePolicy.RulesetTicket), "never set: the ruleset's");
            Assert.That(player.Apply(ruleset).ParkAndRideTicketCents, Is.EqualTo(750), "the player's fares keep the ruleset's ticket");
        }

        [Test]
        public void ThePlayerSetsTheTicketWithTheOtherFares()
        {
            FareRules ruleset = Fares(750);
            var mine = new FarePolicy { Custom = true, SingleCents = 180, MonthlyPassCents = 4_000, ParkAndRideTicketCents = 500 };
            Assert.That(mine.Check(), Is.Null);
            Assert.That(mine.Apply(ruleset).ParkAndRideTicketCents, Is.EqualTo(500));
            mine.ParkAndRideTicketCents = 0;
            Assert.That(mine.Apply(ruleset).ParkAndRideTicketCents, Is.EqualTo(0), "0: no ticket, whatever the ruleset sells");

            // Without Custom the prices are the ruleset's, the ticket too.
            var rulesets = new FarePolicy { Custom = false, ParkAndRideTicketCents = 500 };
            Assert.That(rulesets.Apply(ruleset).ParkAndRideTicketCents, Is.EqualTo(750));

            Assert.That(new FarePolicy { ParkAndRideTicketCents = -2 }.Check(), Is.Not.Null);
            Assert.That(new FarePolicy { ParkAndRideTicketCents = FarePolicy.MaxParkAndRideTicketCents + 1 }.Check(), Is.Not.Null);
            Assert.That(new FarePolicy { ParkAndRideTicketCents = FarePolicy.MaxParkAndRideTicketCents }.Check(), Is.Null);
            Assert.That(new FarePolicy().Check(), Is.Null, "the ruleset's ticket is allowed");

            // The panel edits from the fares in force; a changed ticket is a change.
            FarePolicy edit = FarePolicy.From(ruleset, null);
            Assert.That(edit.ParkAndRideTicketCents, Is.EqualTo(750));
            FarePolicy same = FarePolicy.From(ruleset, null);
            Assert.That(edit.SameAs(same));
            same.ParkAndRideTicketCents = 700;
            Assert.That(edit.SameAs(same), Is.False);
            var untouched = new FarePolicy { Custom = true, SingleCents = 120 };
            Assert.That(FarePolicy.From(untouched.Apply(ruleset), untouched).ParkAndRideTicketCents, Is.EqualTo(FarePolicy.RulesetTicket),
                "a ticket the player never set stays the ruleset's");
        }

        [Test]
        public void TicketsAreSavedAndOldSavesLoadWithout()
        {
            ParkAndRideSite site = ParkAndRideTests.CarPark(0f, capacity: 10, fee: 100);
            ParkAndRideSites sites = ParkAndRideTests.SitesOf(site);
            Assert.That(sites.Take(1UL, site, 2, 10, ticket: true));
            Assert.That(sites.Take(2UL, site, 1, 10));
            Assert.That(sites.Stats.TicketTrips, Is.EqualTo(2));
            Assert.That(sites.Stats.CarTrips, Is.EqualTo(3));

            var buffer = new MemoryStream();
            using (var w = new BinaryWriter(buffer, System.Text.Encoding.UTF8, true)) sites.Write(w);
            buffer.Position = 0;
            var loaded = new ParkAndRideSites();
            using (var r = new BinaryReader(buffer)) loaded.Read(r, ParkAndRideSites.SaveVersion);
            Assert.That(loaded.Holds(1UL, out ParkAndRideHolding a) && a.Ticket, "the ride back stays paid");
            Assert.That(loaded.Holds(2UL, out ParkAndRideHolding b) && !b.Ticket);
            Assert.That(loaded.Stats.TicketTrips, Is.EqualTo(2));

            // Version 1: no ticket flag on the vehicles, no ticket total.
            var v1 = new MemoryStream();
            using (var w = new BinaryWriter(v1, System.Text.Encoding.UTF8, true))
            {
                w.Write(1);
                w.Write(7UL);
                w.Write((byte)ParkAndRideKind.Car);
                w.Write(77L);
                w.Write(0f);
                w.Write(0f);
                w.Write(1);
                w.Write(10L);
                w.Write(1L); // car trips
                w.Write(0L); // bike trips
                w.Write(0L); // returns
                w.Write(0L); // fetched
                w.Write(900L); // fees
            }

            v1.Position = 0;
            var old = new ParkAndRideSites();
            using (var r = new BinaryReader(v1))
            {
                old.Read(r, 1);
                Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length), "read exactly what version 1 wrote");
            }

            Assert.That(old.Holds(7UL, out ParkAndRideHolding c) && !c.Ticket);
            Assert.That(old.Stats.FeesCents, Is.EqualTo(900));
            Assert.That(old.Stats.TicketTrips, Is.EqualTo(0));
        }
    }
}
