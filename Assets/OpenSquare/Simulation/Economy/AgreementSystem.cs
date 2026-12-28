using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using Unity.Entities;

namespace OpenSquare.Simulation.Economy
{
    /// <summary>
    /// Agreements with the neighbours and the region (issue #336), once a
    /// budget month closes: each agreement in force that month pays or is
    /// paid on its budget line (<see cref="Agreements.Line"/>; transit and
    /// construction shares from that month's spending), the agreements whose
    /// term is over end, and neighbours may come to the city with an
    /// agreement of their own (<see cref="AgreementBook.Approach"/>). Each is
    /// posted to the timeline. Nothing runs in the scenario editor or before
    /// the economy has closed a month.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(EconomySystem))]
    public sealed partial class AgreementSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            if (GameSession.IsScenarioEditor || !MapSession.HasMap) return;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null || budget.History.Count == 0) return;
            BudgetMonth closed = budget.History[budget.History.Count - 1];
            long month = (closed.Year - 1970) * 12L + closed.Month - 1;
            TerrainMap map = MapSession.Current;
            AgreementBook existing = AgreementSession.Of(map);
            if (existing != null && month <= existing.SettledThrough) return;

            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            NeighbourSet neighbours = NeighbourSession.Of(map);
            if (existing == null && (neighbours == null || neighbours.Summed.Count == 0)) return; // nobody to agree with yet
            AgreementBook book = existing ?? AgreementSession.For(map, clock.WorldSeed);

            // A neighbour merged into the city (issue #337) is gone from the set: its agreements end, unpaid for the month.
            if (neighbours != null)
            {
                foreach (Agreement a in book.ForgetPartnersGone(n => neighbours.Find(n) != null))
                {
                    NotificationFeed.Post(clock.CalendarMs, NotificationArea.Politics, Importance.Info,
                        // TRANSLATORS: A text in the agreement system. {0} is a value
                        Translations.T("Agreement {0} ends", a.Id),
                        // TRANSLATORS: A text in the agreement system. {0} is the describe
                        Translations.T("The partner is now part of the municipality: {0}.", Agreements.Describe(a.Terms)), null, "agreements");
                }
            }

            MunicipalBudget regionBudget = GovernanceSession.Region?.Budget;
            var works = new FundedWorks { NotTheCitys = tag => NotTheCitys(budget, closed, tag), Serving = (partner, tag) => ServingCents(map, budget, partner, tag) };
            foreach (AgreementPayment p in book.Settle(month, closed.Expenses, partner => ServedPermille(map, partner), works))
            {
                if (p.Cents > 0) budget.Receive(p.Line, p.Cents);
                else budget.Pay(p.Line, -p.Cents);
                // The region's co-funding comes out of its own budget (issue #1409): no money is made.
                if (regionBudget != null && p.Line == Agreements.Line(AgreementKind.RegionalFunding))
                {
                    string line = "cofunding:town_" + GovernanceSession.HomeMunicipality;
                    if (p.Cents > 0) regionBudget.Pay(line, p.Cents);
                    else regionBudget.Receive(line, -p.Cents); // its share of what was undone (#1786)
                }
            }

            TakePartnersWaste(book.WasteTonnes(AgreementSide.CityProvides, month));
            // Waste the city sends a partner never fills its own landfills (issue #579).
            OpenSquare.Simulation.Services.WasteFacilitySystem.Of(World)?.SendAway(book.WasteTonnes(AgreementSide.PartnerProvides, month) * 1_000_000L);

            int people = EconomySession.Current.Services.Households.Population;
            foreach (Agreement a in book.Expire(month + 1))
            {
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.Politics, Importance.Info,
                    // TRANSLATORS: A text in the agreement system. {0} is the partner name
                    Translations.T("Agreement with {0} has run its term", PartnerName(neighbours, a.Terms.Partner)),
                    // TRANSLATORS: A text in the agreement system. {0} is the describe
                    Translations.T("It ended as agreed: {0}. Relations with the partner are better for it.", Agreements.Describe(a.Terms)), null, "agreements");
            }

            // The region's president (issue #1408): what they did not answer in time, or everything while
            // nobody holds the office, the game answers for the region; its offers past their month lapse.
            Agreements.Partner(neighbours, AgreementBook.Region, people, out AgreementPartner region);
            bool regionPlayed = RegionalOffice.Played(Permissions.RegionFunding);
            foreach ((RegionAsk ask, RegionOffer offer) in book.AnswerForRegion(month + 1, regionPlayed, region, people))
            {
                // Its president let the request wait (issue #1409): the town's voters hold it against them.
                if (regionPlayed) GovernanceSession.Region?.Note(GovernanceSession.HomeMunicipality, RegionDeed.LeftToFormula);

                NotificationFeed.Post(clock.CalendarMs, NotificationArea.Politics, Importance.Notable,
                    offer != null
                        // TRANSLATORS: A notification title: the game answered the town's request for regional co-funding for the region (issue #1408)
                        ? Translations.T("The region answers: an offer")
                        // TRANSLATORS: A notification title: the game refused the town's request for regional co-funding for the region (issue #1408)
                        : Translations.T("The region answers: no"),
                    offer != null
                        // TRANSLATORS: A notification: the region's answer to the town's request. {0} is the terms; {1} is the months the offer stands
                        ? Translations.T("It offers {0}. Propose the same terms within {1} months to sign them; see 'agreements'.", Agreements.Describe(offer.Terms), AgreementBook.RegionOfferMonths)
                        // TRANSLATORS: A notification: the region has nothing to offer for the town's request. {0} is the terms asked
                        : Translations.T("It has nothing left to give for {0}.", Agreements.Describe(ask.Terms)), null, "agreements");
            }

            List<AgreementTerms> approaches = book.Approach(month + 1, Agreements.Neighbours(neighbours), people);
            foreach (AgreementTerms t in approaches)
            {
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.Politics, Importance.Notable,
                    // TRANSLATORS: A text in the agreement system. {0} is the partner name
                    Translations.T("{0} proposes an agreement", PartnerName(neighbours, t.Partner)),
                    // TRANSLATORS: A text in the agreement system. {0} is the describe; {1} is the offer months
                    Translations.T("It offers {0}. The offer stands for {1} months; see 'agreements'.", Agreements.Describe(t), AgreementBook.OfferMonths), null, "agreements");
            }
        }

        /// <summary>
        /// The waste the city agreed to take (issue #579) goes into its own
        /// facilities, as its trucks' loads do: its landfills fill with what
        /// is not recycled, composted or burnt (the partner's lorries bring it
        /// to the first landfill, so no haul is the city's). What finds no room
        /// is exported in bulk, at the city's cost, as its own waste would be.
        /// </summary>
        void TakePartnersWaste(long tonnes)
        {
            OpenSquare.Core.Services.WasteFacilities facilities = OpenSquare.Simulation.Services.WasteFacilitySystem.Of(World);
            if (tonnes <= 0 || facilities == null) return;
            float x = 0f, z = 0f;
            foreach (OpenSquare.Core.Services.WasteFacilitySite site in facilities.Sites)
            {
                if (site.Kind == OpenSquare.Core.Services.WasteFacilityKind.Landfill)
                {
                    x = site.X;
                    z = site.Z;
                    break;
                }
            }

            facilities.Accept(new OpenSquare.Core.Services.WasteLoad { Depot = -1, X = x, Z = z, Grams = tonnes * 1_000_000L });
        }

        /// <summary>A line serves a neighbour when one of its stops is within this of its land, metres.</summary>
        public const float ServesWithinMetres = 500f;

        /// <summary>
        /// The share of the city's transit lines that serve <paramref name="partner"/>
        /// (issue #579), thousandths: those with a stop on its land or within
        /// <see cref="ServesWithinMetres"/> of it. A partner the territory draws
        /// no shape for, or a city with no lines, counts every line (1000).
        /// </summary>
        int ServedPermille(TerrainMap map, byte partner)
        {
            Municipality land = map?.Territory?.Find(partner);
            if (land == null || !land.HasShape) return 1000;
            EntityManager em = EntityManager;
            int lines = 0, serving = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Transport.BusLine>(), ComponentType.ReadOnly<Transport.BusLineStop>()))
            using (Unity.Collections.NativeArray<Entity> all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                foreach (Entity line in all)
                {
                    lines++;
                    DynamicBuffer<Transport.BusLineStop> stops = em.GetBuffer<Transport.BusLineStop>(line, true);
                    for (int k = 0; k < stops.Length; k++)
                    {
                        Entity stop = stops[k].Stop;
                        if (!em.HasComponent<Transport.TransportFacility>(stop)) continue;
                        Unity.Mathematics.float3 p = em.GetComponentData<Transport.TransportFacility>(stop).Position;
                        if (land.Contains(p.x, p.z) || land.DistanceTo(p.x, p.z) <= ServesWithinMetres)
                        {
                            serving++;
                            break;
                        }
                    }
                }
            }

            return lines == 0 ? 1000 : serving * 1000 / lines;
        }

        /// <summary>Works serve a neighbour when they are on its land or within this of it, metres.</summary>
        public const float WorksServeWithinMetres = 2_000f;

        /// <summary>What of the closed month's <paramref name="tag"/> construction came back for what was undone or is covered by grants (#1786), cents.</summary>
        static long NotTheCitys(MunicipalBudget budget, BudgetMonth closed, string tag)
        {
            closed.Income.TryGetValue("refund:" + tag, out long cents);
            foreach (MonthWork w in budget.ClosedWorks)
            {
                if (w.Tag == tag) cents += w.GrantedCents;
            }

            return cents;
        }

        /// <summary>
        /// What the closed month's works of <paramref name="tag"/> that serve <paramref name="partner"/> cost beyond
        /// their grants (#1786), as <see cref="ServedPermille"/> for transit: all of them for a partner the territory draws no shape for.
        /// </summary>
        static long ServingCents(TerrainMap map, MunicipalBudget budget, byte partner, string tag)
        {
            Municipality land = map?.Territory?.Find(partner);
            if (land == null || !land.HasShape) return long.MaxValue;
            long cents = 0;
            foreach (MonthWork w in budget.ClosedWorks)
            {
                if (w.Tag != tag || float.IsNaN(w.X) || float.IsNaN(w.Z)) continue;
                if (land.Contains(w.X, w.Z) || land.DistanceTo(w.X, w.Z) <= WorksServeWithinMetres) cents += w.Cents - w.GrantedCents;
            }

            return cents;
        }

        static string PartnerName(NeighbourSet neighbours, byte number)
        {
            // TRANSLATORS: A text in the agreement system. Short text: keep the translation short too
            if (number == AgreementBook.Region) return Translations.T("the region");
            string name = neighbours?.Find(number)?.Name;
            // TRANSLATORS: A text in the agreement system. {0} is the number
            return string.IsNullOrEmpty(name) ? Translations.T("neighbouring municipality {0}", number) : name;
        }
    }

    /// <summary>
    /// The agreements with the neighbours and the region (issue #336) as
    /// <see cref="AgreementBook.Write"/> writes them: the seed, the next
    /// number, the last month settled, relations with each partner, the
    /// agreements in force (terms, start, what was paid under a ceiling) and
    /// the talks under way. A save made before agreements existed opens with
    /// none.
    /// </summary>
    [SaveSection]
    public sealed class AgreementSaveSection : SaveSection
    {
        public override string Id => "politics.agreements";
        public override int Version => AgreementBook.SaveVersion;

        /// <summary>After the neighbours (6) and the utility trade (168).</summary>
        public override int Order => 169;

        public override void Write(SaveWriter w)
        {
            AgreementBook book = MapSession.HasMap ? AgreementSession.Of(MapSession.Current) : null;
            w.Out.Write(book != null);
            book?.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            if (r.In.ReadBoolean()) AgreementSession.Set(MapSession.Current, AgreementBook.Read(r.In, r.Version));
            else AgreementSession.Clear();
        }

        public override void ReadMissing(SaveReader r) => AgreementSession.Clear();
    }
}
