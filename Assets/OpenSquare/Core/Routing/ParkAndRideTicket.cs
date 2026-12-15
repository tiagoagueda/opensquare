using System;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Routing
{
    /// <summary>What a park-and-ride trip pays, with or without the ticket (see <see cref="ParkAndRideTicket"/>).</summary>
    public struct ParkAndRideTicketQuote
    {
        /// <summary>The ticket is offered here and cheaper than paying each part: the trip buys it.</summary>
        public bool Ticket;

        /// <summary>The ticket's price, cents (0 without one).</summary>
        public long PriceCents;

        /// <summary>Of the price, the parking: the car park's own fee for the stay, at most the price. Booked as the parking fee is.</summary>
        public long ParkingShareCents;

        /// <summary>Of the price, the rest: fare income of the line boarded first.</summary>
        public long FareShareCents;

        /// <summary>
        /// The fare the trip out weighs in mode choice, cents: the ticket less
        /// the ride back it pays for (never below 0) with the ticket, else the
        /// fare out.
        /// </summary>
        public long ChoiceFareCents;

        /// <summary>The parking fee the trip out weighs, cents: none with the ticket (it is in the price), else the car park's fee for the stay.</summary>
        public long ChoiceFeeCents;
    }

    /// <summary>
    /// The park-and-ride ticket (issue #720): one price, set by the fares'
    /// <see cref="FareRules.ParkAndRideTicketCents"/> (0: none, the default),
    /// for parking at a municipal park-and-ride car park for the stay and
    /// the rides on to the destination and back. A traveller buys it when it
    /// costs less than the car park's fee and the two fares on their own,
    /// each at their own concession or pass; the price itself is the same for
    /// everyone. Paid once, on the way out: the parking share as the car
    /// park's fee, the rest as fare income; the ride back is then free.
    /// Integer cents only, so every machine agrees.
    /// </summary>
    public static class ParkAndRideTicket
    {
        /// <summary>Whether the ticket is sold at this site: a car park the municipality runs, with a price set.</summary>
        public static bool OfferedAt(FareRules fares, ParkAndRideSite site) =>
            fares != null && fares.ParkAndRideTicketCents > 0 && site != null && site.Kind == ParkAndRideKind.Car && site.Municipal;

        /// <summary>
        /// What a park-and-ride trip pays at <paramref name="site"/>, cents:
        /// the ticket when it is offered and cheaper than
        /// <paramref name="feeCents"/> (the car park's fee for the stay) plus
        /// <paramref name="fareOutCents"/> and <paramref name="fareBackCents"/>;
        /// else each on its own, as without a ticket.
        /// </summary>
        public static ParkAndRideTicketQuote Quote(FareRules fares, ParkAndRideSite site, long feeCents, long fareOutCents, long fareBackCents)
        {
            feeCents = Math.Max(0L, feeCents);
            fareOutCents = Math.Max(0L, fareOutCents);
            fareBackCents = Math.Max(0L, fareBackCents);
            var separate = new ParkAndRideTicketQuote { ChoiceFareCents = fareOutCents, ChoiceFeeCents = feeCents };
            if (!OfferedAt(fares, site))
            {
                return separate;
            }

            long price = fares.ParkAndRideTicketCents;
            if (price >= feeCents + fareOutCents + fareBackCents)
            {
                return separate;
            }

            long parking = Math.Min(feeCents, price);
            return new ParkAndRideTicketQuote
            {
                Ticket = true,
                PriceCents = price,
                ParkingShareCents = parking,
                FareShareCents = price - parking,
                ChoiceFareCents = Math.Max(0L, price - fareBackCents),
                ChoiceFeeCents = 0L,
            };
        }

        /// <summary>
        /// A combined route's generalised seconds with <paramref name="feeCents"/>
        /// of parking taken out again (the ticket pays it), at the value of
        /// time of the <paramref name="costs"/> it was found with; never below 0.
        /// </summary>
        public static float WithoutFee(float generalisedSeconds, long feeCents, RouteCosts costs)
        {
            if (feeCents <= 0 || costs == null)
            {
                return generalisedSeconds;
            }

            return Math.Max(0f, generalisedSeconds - feeCents * costs.CentsToSeconds);
        }
    }
}
