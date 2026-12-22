using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The <c>agreements</c> console command: agreements with the neighbours and the region (issue #336; see docs/COMMANDS.md).</summary>
    static class AgreementsConsole
    {
        const string UsageText =
            "Usage: agreements | partners | propose <partner> waste take|send <tonnes> <euros a tonne> <months> | propose <partner> transit <share %> <months> | " +
            "propose <partner> cover give|get <euros a month> <months> | propose <partner|region> costs roads|transport|utilities|services <share %> <ceiling euros> <months> | " +
            "accept <talks> | end <agreement> | take <region offer> | answer <request> yes|no | " +
            "offer roads|transport|utilities|services <share %> <ceiling euros> <months> [request]";

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "agreements",
                Usage = "| partners | propose <partner> <kind> ... | accept <talks> | end <agreement> | take <region offer> | answer <request> yes|no | offer <kind> <share %> <ceiling euros> <months> [request]",
                Help = "Lists the agreements with neighbouring municipalities and the region, and the talks under way; lists the partners with their relations and what each would open with; proposes an agreement (waste disposal, shared public transport, emergency cover, cost sharing with a neighbour, co-funding from the region), which the partner accepts, counters or refuses; accepts a counter-proposal or an offer; or ends an agreement early. Takes up an offer of the region's. As the regional president: answers the town's requests for co-funding, or offers co-funding (as a counter to a request, with its number).",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            if (!MapSession.HasMap || !TryClock(out SimClock clock)) return Translations.T("No map is open.");
            string verb = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;
            switch (verb)
            {
                case "":
                    return List(clock);
                case "partners":
                    return Partners(clock);
                case "propose":
                    return Propose(args);
                case "accept":
                    return Accept(args, clock);
                case "take":
                    return TakeRegionOffer(args, clock);
                case "answer":
                    if (args.Length < 3 || !int.TryParse(args[1], NumberStyles.Integer, Inv, out int ask) || (args[2] != "yes" && args[2] != "no")) return UsageText;
                    CommandQueue.Enqueue(new AnswerRegionalFundingCommand(ask, args[2] == "yes"));
                    // TRANSLATORS: Console output: the regional president's answer to a request is sent (issue #1408)
                    return Translations.T("Answered from the next tick; the answer goes to the timeline.");
                case "offer":
                    return OfferAsRegion(args);
                case "end":
                    if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, Inv, out int id)) return UsageText;
                    CommandQueue.Enqueue(new EndAgreementCommand(id));
                    // TRANSLATORS: Console output in the agreements console. {0} is a value
                    return Translations.T("Agreement {0} ends from the next tick.", id);
                default:
                    return UsageText;
            }
        }

        static string List(SimClock clock)
        {
            AgreementBook book = AgreementSession.Of(MapSession.Current);
            if (book == null || book.All.Count == 0 && book.Talks.Count == 0 && book.RegionAsks.Count == 0 && book.RegionOffers.Count == 0) return Translations.T("No agreements with the neighbours or the region. See 'agreements partners'.");
            long month = GameCalendar.MonthNumber(clock.CalendarMs);
            NeighbourSet neighbours = NeighbourSession.Of(MapSession.Current);
            var sb = new StringBuilder();
            foreach (Agreement a in book.All)
            {
                // TRANSLATORS: Console output in the agreements console. {0} is a value; {1} is the name; {2} is the t; {3} is the describe; {4} is the max; {5} is an amount of money
                sb.Append(Translations.T("{0}: {1}, {2}: {3}; {4} months left, last month {5}",
                    a.Id, Name(neighbours, a.Terms.Partner), Translations.T(Agreements.KindName(a.Terms.Kind)), Agreements.Describe(a.Terms),
                    a.EndMonth - System.Math.Max(month, a.StartMonth), MunicipalBudget.Money(a.LastMonthCents))).Append('\n');
            }

            for (int i = 0; i < book.Talks.Count; i++)
            {
                AgreementTalks t = book.Talks[i];
                if (month < t.CooldownUntil)
                {
                    // TRANSLATORS: Console output in the agreements console. {0} is a value; {1} is the name; {2} is the t; {3} is the month
                    sb.Append(Translations.T("Talks {0} with {1} on {2}: broken off, {3} months before they may resume",
                        i + 1, Name(neighbours, t.Partner), Translations.T(Agreements.KindName(t.Kind)), t.CooldownUntil - month)).Append('\n');
                }
                else if (t.HasOffer)
                {
                    sb.Append(t.OfferUntil != 0
                        // TRANSLATORS: Console output in the agreements console. {0} is a value; {1} is the name; {2} is the describe
                        ? Translations.T("Talks {0}: {1} offers {2}; 'agreements accept {0}' to take it", i + 1, Name(neighbours, t.Partner), Agreements.Describe(t.Offer))
                        // TRANSLATORS: Console output in the agreements console. {0} is a value; {1} is the name; {2} is the describe; {3} is the round; {4} is the counter rounds
                        : Translations.T("Talks {0}: {1} counters with {2} (round {3} of {4}); 'agreements accept {0}' to take it",
                            i + 1, Name(neighbours, t.Partner), Agreements.Describe(t.Offer), t.Round, AgreementBook.CounterRounds)).Append('\n');
                }
            }

            // The region's president (issue #1408): requests waiting for them, the region's offers.
            foreach (RegionAsk ask in book.RegionAsks)
            {
                // TRANSLATORS: Console output: a request for regional co-funding waiting for the regional president (issue #1408). {0} is its number; {1} is the terms; {2} is the months left to answer
                sb.Append(Translations.T("Request {0} to the region: {1}; the regional president answers within {2} months ('agreements answer {0} yes|no')",
                    ask.Id, Agreements.Describe(ask.Terms), System.Math.Max(0, ask.Month + AgreementBook.RegionAnswerMonths - month))).Append('\n');
            }

            foreach (RegionOffer offer in book.RegionOffers)
            {
                // TRANSLATORS: Console output: an offer of regional co-funding the town has not taken up (issue #1408). {0} is its number; {1} is the terms; {2} is the months it still stands
                sb.Append(Translations.T("Offer {0} from the region: {1}; stands {2} more months ('agreements take {0}')",
                    offer.Id, Agreements.Describe(offer.Terms), System.Math.Max(0, offer.UntilMonth - month))).Append('\n');
            }

            return sb.ToString().TrimEnd('\n');
        }

        static string TakeRegionOffer(string[] args, SimClock clock)
        {
            AgreementBook book = AgreementSession.Of(MapSession.Current);
            if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, Inv, out int id)) return UsageText;
            RegionOffer offer = book?.FindRegionOffer(id);
            // TRANSLATORS: Console output: there is no standing offer of the region's with that number (issue #1408)
            if (offer == null || GameCalendar.MonthNumber(clock.CalendarMs) >= offer.UntilMonth) return Translations.T("The region has no such offer standing.");
            CommandQueue.Enqueue(new NegotiateAgreementCommand(offer.Terms));
            return Translations.T("Accepted from the next tick; the agreement may still need the city's vote.");
        }

        // As the regional president (issue #1408): an offer of co-funding, or a counter to a request.
        static string OfferAsRegion(string[] args)
        {
            if (args.Length < 5 || !TryPermille(args[2], out int share) || !TryCents(args[3], out long ceiling) || !int.TryParse(args[4], NumberStyles.Integer, Inv, out int months)) return UsageText;
            int answering = 0;
            if (args.Length > 5 && !int.TryParse(args[5], NumberStyles.Integer, Inv, out answering)) return UsageText;
            var t = new AgreementTerms
            {
                Kind = AgreementKind.RegionalFunding, Partner = AgreementBook.Region, Side = AgreementSide.CityProvides,
                Tag = args[1].ToLowerInvariant(), SharePermille = share, Quantity = ceiling, Months = months,
            };
            CommandQueue.Enqueue(new OfferRegionalFundingCommand(t, answering));
            // TRANSLATORS: Console output: the regional president's offer of co-funding is sent (issue #1408)
            return Translations.T("Offered from the next tick; the offer goes to the timeline.");
        }

        static string Partners(SimClock clock)
        {
            TerrainMap map = MapSession.Current;
            NeighbourSet neighbours = NeighbourSession.For(map, map.Territory, clock.WorldSeed);
            AgreementBook book = AgreementSession.Of(map) ?? new AgreementBook(clock.WorldSeed);
            int people = EconomySession.Current?.Services.Households.Population ?? 0;
            var sb = new StringBuilder();
            foreach (AgreementPartner p in Agreements.Neighbours(neighbours))
            {
                var cover = new AgreementTerms { Kind = AgreementKind.EmergencyCover, Partner = p.Number, Side = AgreementSide.CityProvides, Months = 24 };
                var transit = new AgreementTerms { Kind = AgreementKind.SharedTransit, Partner = p.Number, Side = AgreementSide.CityProvides, Months = 24 };
                var waste = new AgreementTerms { Kind = AgreementKind.WasteDisposal, Partner = p.Number, Side = AgreementSide.CityProvides, Months = 24 };
                // TRANSLATORS: Console output in the agreements console. {0} is the name; {1} is the number; {2} is the population; {3} is the relations; {4} is an amount of money; {5} is the max quantity; {6} is an amount of money; {7} is a value
                sb.Append(Translations.T("{0} ({1}), {2} residents, relations {3}: opens at {4} a tonne for up to {5} t of its waste a month, {6} a month for emergency cover, {7} % of transit running costs",
                    Name(neighbours, p.Number), p.Number, p.Population, book.Relations(p.Number),
                    MunicipalBudget.Money(book.Opening(waste, p, people)), book.MaxQuantity(AgreementKind.WasteDisposal, AgreementSide.CityProvides, p, people, GameCalendar.MonthNumber(clock.CalendarMs)),
                    MunicipalBudget.Money(book.Opening(cover, p, people)), (book.Opening(transit, p, people) / 10.0).ToString("0.#", CultureInfo.CurrentCulture))).Append('\n');
            }

            Agreements.Partner(neighbours, AgreementBook.Region, people, out AgreementPartner region);
            var funding = new AgreementTerms { Kind = AgreementKind.RegionalFunding, Partner = AgreementBook.Region, Side = AgreementSide.CityProvides, Months = 36 };
            // TRANSLATORS: Console output in the agreements console. {0} is the relations; {1} is a value; {2} is an amount of money
            sb.Append(Translations.T("The region (0), relations {0}: co-funds from {1} % of a kind of construction, up to {2} in all",
                book.Relations(AgreementBook.Region), (book.Opening(funding, region, people) / 10.0).ToString("0.#", CultureInfo.CurrentCulture),
                MunicipalBudget.Money(book.MaxQuantity(AgreementKind.RegionalFunding, AgreementSide.CityProvides, region, people, GameCalendar.MonthNumber(clock.CalendarMs)))));
            return sb.ToString();
        }

        static string Propose(string[] args)
        {
            if (args.Length < 3) return UsageText;
            byte partner;
            if (args[1].ToLowerInvariant() == "region") partner = AgreementBook.Region;
            else if (!byte.TryParse(args[1], NumberStyles.Integer, Inv, out partner)) return UsageText;

            var t = new AgreementTerms { Partner = partner, Side = AgreementSide.CityProvides };
            string kind = args[2].ToLowerInvariant();
            int months;
            switch (kind)
            {
                case "waste":
                    if (args.Length < 7 || !TrySide(args[3], "take", "send", out t.Side) || !long.TryParse(args[4], NumberStyles.Integer, Inv, out t.Quantity) ||
                        !TryCents(args[5], out t.PriceCents) || !int.TryParse(args[6], NumberStyles.Integer, Inv, out months)) return UsageText;
                    t.Kind = AgreementKind.WasteDisposal;
                    break;
                case "transit":
                    if (args.Length < 5 || !TryPermille(args[3], out t.SharePermille) || !int.TryParse(args[4], NumberStyles.Integer, Inv, out months)) return UsageText;
                    t.Kind = AgreementKind.SharedTransit;
                    break;
                case "cover":
                    if (args.Length < 6 || !TrySide(args[3], "give", "get", out t.Side) || !TryCents(args[4], out t.PriceCents) ||
                        !int.TryParse(args[5], NumberStyles.Integer, Inv, out months)) return UsageText;
                    t.Kind = AgreementKind.EmergencyCover;
                    break;
                case "costs":
                    if (args.Length < 7 || !TryPermille(args[4], out t.SharePermille) || !TryCents(args[5], out t.Quantity) ||
                        !int.TryParse(args[6], NumberStyles.Integer, Inv, out months)) return UsageText;
                    t.Kind = partner == AgreementBook.Region ? AgreementKind.RegionalFunding : AgreementKind.CostSharing;
                    t.Tag = args[3].ToLowerInvariant();
                    break;
                default:
                    return UsageText;
            }

            t.Months = months;
            CommandQueue.Enqueue(new NegotiateAgreementCommand(t));
            return Translations.T("Proposed from the next tick; the partner's answer goes to the timeline (see 'agreements').");
        }

        static string Accept(string[] args, SimClock clock)
        {
            AgreementBook book = AgreementSession.Of(MapSession.Current);
            if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, Inv, out int n)) return UsageText;
            if (book == null || n < 1 || n > book.Talks.Count || !book.Talks[n - 1].HasOffer) return Translations.T("There are no such talks with an offer on the table.");
            CommandQueue.Enqueue(new NegotiateAgreementCommand(book.Talks[n - 1].Offer));
            return Translations.T("Accepted from the next tick; the agreement may still need the city's vote.");
        }

        static bool TrySide(string word, string cityWord, string partnerWord, out AgreementSide side)
        {
            side = AgreementSide.CityProvides;
            string w = word.ToLowerInvariant();
            if (w == cityWord) return true;
            side = AgreementSide.PartnerProvides;
            return w == partnerWord;
        }

        static bool TryCents(string text, out long cents)
        {
            cents = 0;
            if (!double.TryParse(text, NumberStyles.Float, Inv, out double euros) || euros < 0) return false;
            cents = (long)System.Math.Round(euros * 100);
            return true;
        }

        static bool TryPermille(string text, out int permille)
        {
            permille = 0;
            if (!double.TryParse(text, NumberStyles.Float, Inv, out double percent) || percent < 0 || percent > 100) return false;
            permille = (int)System.Math.Round(percent * 10);
            return true;
        }

        static string Name(NeighbourSet neighbours, byte number)
        {
            // TRANSLATORS: Console output in the agreements console. Short text: keep the translation short too
            if (number == AgreementBook.Region) return Translations.T("the region");
            string name = neighbours?.Find(number)?.Name;
            // TRANSLATORS: Console output in the agreements console. {0} is the number
            return string.IsNullOrEmpty(name) ? Translations.T("neighbouring municipality {0}", number) : name;
        }

        static bool TryClock(out SimClock clock)
        {
            clock = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (q.CalculateEntityCount() != 1) return false;
            clock = q.GetSingleton<SimClock>();
            return true;
        }
    }
}
