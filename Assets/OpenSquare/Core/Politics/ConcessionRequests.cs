using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The decisions about private companies running the town's utilities, as
    /// proposals of kind <see cref="Decisions.Concession"/> (issue #1792,
    /// decided 28 December 2026): handing a whole network or one facility to a
    /// concessionaire, buying one back, and renewing. The ruleset says who
    /// decides; what the city pays picks its tier. Pure.
    /// </summary>
    public static class ConcessionRequests
    {
        /// <summary>Handing a whole network over: rent and no bills for the city, a private company for the customers.</summary>
        public static ProposalRequest Network(int sponsor, UtilityLayer layer, object payload) =>
            // TRANSLATORS: A proposal's title. {0} is a utility network, such as "water distribution"
            Of(sponsor, "Hand over to a concessionaire: {0}", new object[] { Name(layer) }, 0, new Ideology(50, 0, 10, 0), services: -300, taxes: 600, payload);

        /// <summary>One facility a concessionaire builds and runs; <paramref name="totalCents"/> is all its fees together.</summary>
        public static ProposalRequest Facility(int sponsor, string nameEnglish, long totalCents, int years, MapPoint at, object payload)
        {
            // TRANSLATORS: A proposal's title. {0} is a facility, such as "Water tower"; {1} is an amount of money; {2} is a number of years
            ProposalRequest r = Of(sponsor, "A concessionaire builds and runs {0}, for {1} over {2} years",
                new object[] { new LocalText(nameEnglish ?? string.Empty), LocalText.Money(totalCents), years }, totalCents, new Ideology(30, 0, 20, 0), services: 800, taxes: -Weight(totalCents), payload);
            r.HasLocation = true;
            r.Location = at;
            return r;
        }

        /// <summary>
        /// Buying a network or a facility back before its term ends, for <paramref name="costCents"/>.
        /// <paramref name="facility"/>: the facility's id, 0 for a network: one turned down is not the next of its type (issue #1789).
        /// </summary>
        public static ProposalRequest BuyBack(int sponsor, LocalText what, long costCents, object payload, ulong facility = 0)
        {
            // TRANSLATORS: A proposal's title. {0} is a utility network or facility, such as "water distribution"; {1} is an amount of money
            ProposalRequest r = Of(sponsor, "Buy back from the concessionaire: {0}, for {1}", new object[] { what, LocalText.Money(costCents) }, costCents, new Ideology(-40, 0, 0, 0),
                services: 500, taxes: -Weight(costCents), payload);
            if (facility != 0) r.Matter = new ProposalMatter { Id = FormattableString.Invariant($"buy_back:{facility}") };
            return r;
        }

        /// <summary>Another term for a network's concession at the end of this one.</summary>
        public static ProposalRequest Renewal(int sponsor, UtilityLayer layer, int years, object payload) =>
            // TRANSLATORS: A proposal's title. {0} is a utility network, such as "water distribution"; {1} is a number of years
            Of(sponsor, "Renew the concession: {0}, for {1} more years", new object[] { Name(layer), years }, 0, new Ideology(30, 0, 0, 0), services: 0, taxes: 200, payload);

        public static LocalText Name(UtilityLayer layer) => new LocalText(UtilityConcessions.LayerName(layer));

        /// <summary>What a bill weighs on the taxes: 1 M of it 100 bp, up to 1 500 bp, as public works (<see cref="PublicWorks.Request"/>).</summary>
        static int Weight(long cents) => cents <= 0 ? 0 : (int)Math.Min(1_500, cents / 1_000_000_00L * 100 + 100);

        static ProposalRequest Of(int sponsor, [Localised] string title, object[] args, long costCents, Ideology stance, int services, int taxes, object payload)
        {
            var city = new int[Topics.Count];
            city[(int)Topic.Services] = services;
            city[(int)Topic.Taxes] = taxes;
            return new ProposalRequest
            {
                Kind = Decisions.Concession,
                Title = title,
                TitleArgs = args,
                CostCents = Math.Max(0, costCents),
                SponsorParty = sponsor,
                Stance = stance,
                CityImpactBp = city,
                Payload = payload,
            };
        }
    }
}
