using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    /// <summary>Where a proposal is on its way to a decision.</summary>
    public enum ProposalStage : byte
    {
        /// <summary>Public consultation: residents and petitions have their say.</summary>
        Consultation,

        /// <summary>Waiting for the national government's opinion.</summary>
        StateOpinion,

        /// <summary>On the agenda of an elected body; voted on <see cref="Proposal.StageEndsDay"/>.</summary>
        AwaitingVote,

        /// <summary>A local referendum, held on <see cref="Proposal.StageEndsDay"/>.</summary>
        Referendum,

        /// <summary>For the mayor (or the state) to decide.</summary>
        AwaitingDecision,

        /// <summary>Approved; opponents may still go to court until <see cref="Proposal.StageEndsDay"/>.</summary>
        ChallengeWindow,

        /// <summary>Before a court until <see cref="Proposal.StageEndsDay"/>; nothing happens on the ground meanwhile.</summary>
        InCourt,

        /// <summary>Approved and in force: the decision is carried out.</summary>
        Enacted,

        Rejected,

        /// <summary>A court annulled the approval.</summary>
        StruckDown,

        Withdrawn,
    }

    /// <summary>What happens when a proposal is enacted, for decisions politics itself can carry out (motions, AI mayors).</summary>
    public struct ProposalEffect
    {
        /// <summary>The decision kind (for example "tax_rate"); null when the requesting system carries the proposal out itself.</summary>
        public string Kind;

        /// <summary>What it applies to: a tax id, a promise tag...</summary>
        public string Target;

        /// <summary>The new value: a rate in basis points, an amount in cents.</summary>
        public long Value;
    }

    /// <summary>What a system or the player asks politics to decide.</summary>
    public struct ProposalRequest
    {
        /// <summary>A decision kind from <see cref="Decisions"/> (mods may add their own).</summary>
        public string Kind;

        /// <summary>English, shown to the player, with <c>{0}</c> for <see cref="TitleArgs"/>: "Landfill at {0}".</summary>
        [Localised]
        public string Title;

        public object[] TitleArgs;

        public long CostCents;

        public bool HasLocation;
        public MapPoint Location;

        /// <summary>How far its effects on neighbours reach, in metres (0: not a local matter).</summary>
        public int RadiusM;

        /// <summary>What it does to neighbours, per topic (index by <see cref="Topic"/>), -10 000 to 10 000.</summary>
        public int[] LocalImpactBp;

        /// <summary>
        /// What the ruleset's tiers judge it by when that is more than <see cref="CostCents"/> (issue #1786): a loan with
        /// what was borrowed over the last year, an extension with the building it is part of. So a sum is not cut into slices
        /// the mayor decides alone. 0: its own cost.
        /// </summary>
        public long JudgedCents;

        /// <summary>The amount that picks the approval tier.</summary>
        public long TierCents => Math.Max(CostCents, JudgedCents);

        /// <summary>What it does for the whole town, per topic.</summary>
        public int[] CityImpactBp;

        /// <summary>Where it pushes the town on the ideology axes.</summary>
        public Ideology Stance;

        /// <summary>The ruleset marks it contested, or the requester knows it will be (a landfill, a big road, a tower in a historic area).</summary>
        public bool Contested;

        public ProposalEffect Effect;

        /// <summary>
        /// Whatever the requester needs back when it is enacted or rejected (for
        /// example the command to apply). Not looked at by politics. Saved games
        /// keep it while the proposal is open when it is an <see cref="IProposalPayload"/>.
        /// </summary>
        public object Payload;

        /// <summary>Who proposes it: a party id, or -1 for the mayor's office.</summary>
        public int SponsorParty;

        /// <summary>What it is about, where the rest does not tell it from other proposals of its kind (issue #1789).</summary>
        public ProposalMatter Matter;
    }

    /// <summary>
    /// The requests for the player's money and transit decisions, so their
    /// commands go through <see cref="PoliticsSession.Gate"/> the way tax
    /// changes do. Each names its decision kind, so the ruleset's approvals
    /// for that kind (and for the amount, where its tiers go by amount) say
    /// who decides. <paramref name="payload"/> is the command to carry out
    /// once enacted.
    /// </summary>
    public static class PlayerRequests
    {
        /// <summary>
        /// Borrowing from a bank: decided by the tier for the amount borrowed, with <paramref name="borrowedThisYearCents"/> already borrowed over the last twelve months (issue #1786). Effect: the amount, and the years in <see cref="ProposalEffect.Target"/>.
        /// <paramref name="startUp"/> (issue #882): a town with no debt borrowing a small sum (<see cref="IsStartUpLoan"/>), which no party
        /// opposes on principle: its stance is neutral, so only loyalty and the residents move the parties, and the opposition abstains.
        /// </summary>
        public static ProposalRequest Loan(int sponsor, long amountCents, int years, object payload, bool startUp = false, long borrowedThisYearCents = 0)
        {
            var city = new int[Topics.Count];
            city[(int)Topic.Services] = 600;
            city[(int)Topic.Taxes] = -600; // debt is paid back from taxes
            return new ProposalRequest
            {
                Kind = Decisions.Loan,
                // TRANSLATORS: A heading in the player requests. {0} is a value; {1} is a value
                Title = "Take out a {1}-year loan of {0}",
                TitleArgs = new object[] { LocalText.Money(amountCents), years },
                CostCents = amountCents,
                JudgedCents = amountCents + Math.Max(0, borrowedThisYearCents),
                SponsorParty = sponsor,
                Stance = startUp ? default : new Ideology(-30, 0, 20, 0),
                CityImpactBp = city,
                Effect = new ProposalEffect { Kind = Decisions.Loan, Target = years.ToString(System.Globalization.CultureInfo.InvariantCulture), Value = amountCents },
                Payload = payload,
            };
        }

        /// <summary>
        /// A town's first, small loan (issue #882): no debt yet, and the loan is at most half the legal debt
        /// limit, which for a new town is at least its starting money. The assembly lets it through
        /// (<see cref="Loan"/>, startUp), so a new town can count on it to lay its first streets.
        /// </summary>
        public static bool IsStartUpLoan(long debtCents, long debtLimitCents, long amountCents) =>
            debtCents <= 0 && amountCents > 0 && amountCents <= debtLimitCents / 2;

        /// <summary>
        /// Declaring the insolvent municipality bankrupt (decision kind
        /// <c>bankruptcy</c>, issue #306): the state takes over the finances,
        /// taxes go to their maximum, borrowing and spending are held down.
        /// Effect: the kind only, with the debt in cents. <paramref name="payload"/>
        /// is the command that declares it once enacted.
        /// </summary>
        public static ProposalRequest Bankruptcy(int sponsor, long debtCents, object payload)
        {
            var city = new int[Topics.Count];
            city[(int)Topic.Taxes] = -1_500; // taxes at their maximum
            city[(int)Topic.Services] = 500; // the bills get paid again
            return new ProposalRequest
            {
                Kind = Decisions.Bankruptcy,
                // TRANSLATORS: A heading in the player requests. {0} is a value
                Title = "Declare the municipality bankrupt, with debts of {0}",
                TitleArgs = new object[] { LocalText.Money(debtCents) },
                SponsorParty = sponsor,
                Stance = new Ideology(30, 0, -20, 0),
                CityImpactBp = city,
                Effect = new ProposalEffect { Kind = Decisions.Bankruptcy, Value = debtCents },
                Payload = payload,
            };
        }

        /// <summary>
        /// Annexing part of a neighbouring municipality (decision kind
        /// <c>annexation</c>, issue #337; courts can hear a challenge): the
        /// land within <paramref name="radiusM"/> of <paramref name="location"/>
        /// that is the neighbour's becomes the municipality's. <paramref name="neighbourName"/>
        /// is its name (not translated) or a <see cref="LocalText"/> for an
        /// unnamed one. Effect: the kind, the neighbour's number in
        /// <see cref="ProposalEffect.Value"/>; the area is only in
        /// <paramref name="payload"/> (the player's command, kept by saved games).
        /// </summary>
        public static ProposalRequest Annexation(int sponsor, object neighbourName, byte neighbour, double hectares, long residents,
            MapPoint location, int radiusM, object payload)
        {
            var city = new int[Topics.Count];
            city[(int)Topic.Housing] = 400; // room to grow
            city[(int)Topic.Jobs] = 300;
            city[(int)Topic.Services] = -300; // more land for the same services
            var local = new int[Topics.Count];
            local[(int)Topic.Noise] = -300; // building on the old edge of town
            return new ProposalRequest
            {
                Kind = Decisions.Annexation,
                // TRANSLATORS: A heading in the player requests. {0} is a value; {1} is a value; {2} is a value
                Title = "Annex {1} of {0}, with about {2} residents",
                TitleArgs = new object[] { neighbourName ?? string.Empty, LocalText.Area(Math.Round(hectares * 10_000)), residents },
                HasLocation = true,
                Location = location,
                RadiusM = radiusM,
                SponsorParty = sponsor,
                Stance = new Ideology(0, -10, 40, 0),
                CityImpactBp = city,
                LocalImpactBp = local,
                Contested = true,
                Effect = new ProposalEffect { Kind = Decisions.Annexation, Value = neighbour },
                Payload = payload,
            };
        }

        /// <summary>
        /// Merging a whole neighbouring municipality into this one (decision
        /// kind <c>merger</c>, issue #337): all its land becomes the
        /// municipality's and it stops being a neighbour. Effect: the kind and
        /// the neighbour's number in <see cref="ProposalEffect.Value"/>, so it
        /// is carried out even when a save could not bring the command back.
        /// </summary>
        public static ProposalRequest Merger(int sponsor, object neighbourName, byte neighbour, long residents, object payload)
        {
            var city = new int[Topics.Count];
            city[(int)Topic.Housing] = 600;
            city[(int)Topic.Jobs] = 500;
            city[(int)Topic.Services] = -600; // the same council for many more people, at first
            city[(int)Topic.Taxes] = -300;
            return new ProposalRequest
            {
                Kind = Decisions.Merger,
                // TRANSLATORS: A heading in the player requests. {0} is a value; {1} is a value
                Title = "Merge with {0} and its {1} residents",
                TitleArgs = new object[] { neighbourName ?? string.Empty, residents },
                SponsorParty = sponsor,
                Stance = new Ideology(0, 0, 50, 10),
                CityImpactBp = city,
                Contested = true,
                Effect = new ProposalEffect { Kind = Decisions.Merger, Value = neighbour },
                Payload = payload,
            };
        }

        /// <summary>A new amount for a municipal fee. Effect: the fee id and the new amount.</summary>
        public static ProposalRequest Fee(int sponsor, string feeId, string feeName, long nowCents, long cents, object payload)
        {
            bool raise = cents > nowCents;
            var city = new int[Topics.Count];
            city[(int)Topic.Taxes] = raise ? -1_000 : 1_000;
            city[(int)Topic.Services] = raise ? 400 : -400;
            return new ProposalRequest
            {
                Kind = Decisions.Fees,
                // TRANSLATORS: "Raise {0} to {1} a month": A heading in the player requests. {0} is a value; {1} is a value | "Cut {0} to {1} a month": A heading in the player requests. {0} is a value; {1} is a value
                Title = raise ? "Raise {0} to {1} a month" : "Cut {0} to {1} a month",
                TitleArgs = new object[] { new LocalText(feeName ?? feeId), LocalText.Money(cents) },
                SponsorParty = sponsor,
                Stance = new Ideology(raise ? -30 : 30, 0, 0, 0),
                CityImpactBp = city,
                Effect = new ProposalEffect { Kind = Decisions.Fees, Target = feeId, Value = cents },
                Payload = payload,
            };
        }

        /// <summary>
        /// A public service's new level (decision kind <c>service_level</c>, issue #1796), basis points of its full
        /// staff. Effect: the category's id and the new level.
        /// </summary>
        public static ProposalRequest ServiceLevel(int sponsor, string categoryId, string categoryName, int nowBp, int levelBp, object payload) =>
            LevelChange(sponsor, categoryId, levelBp > nowBp
                    // TRANSLATORS: A heading in the player requests. {0} is a public service; {1} is a percentage
                    ? Translations.Mark("Raise {0} to a level of {1}")
                    // TRANSLATORS: A heading in the player requests. {0} is a public service; {1} is a percentage
                    : Translations.Mark("Cut {0} to a level of {1}"),
                new object[] { new LocalText(categoryName ?? categoryId), LocalText.Percent(levelBp) }, levelBp > nowBp, levelBp, payload);

        /// <summary>The <see cref="ProposalEffect.Target"/> of a change of the winter service, which is no service category.</summary>
        public const string WinterService = "winter";

        /// <summary>A new number of ploughs and gritters for the winter (decision kind <c>service_level</c> too). Effect: <see cref="WinterService"/> and the level.</summary>
        public static ProposalRequest Winter(int sponsor, int nowTrucks, int trucks, int level, object payload) =>
            // TRANSLATORS: A heading in the player requests. {0} is a number of ploughs and gritters
            LevelChange(sponsor, WinterService, Translations.Mark("Keep {0} trucks for the winter service"), new object[] { trucks }, trucks > nowTrucks, level, payload, ProposalMatter.Change(WinterService, nowTrucks, trucks));

        static ProposalRequest LevelChange(int sponsor, string target, string title, object[] args, bool raise, long value, object payload, ProposalMatter matter = default)
        {
            var city = new int[Topics.Count];
            city[(int)Topic.Services] = raise ? 600 : -600;
            city[(int)Topic.Taxes] = raise ? -200 : 200;
            return new ProposalRequest
            {
                Kind = Decisions.ServiceLevel,
                Title = title,
                TitleArgs = args,
                SponsorParty = sponsor,
                Stance = new Ideology(raise ? -30 : 30, 0, 0, 0),
                CityImpactBp = city,
                Effect = new ProposalEffect { Kind = Decisions.ServiceLevel, Target = target, Value = value },
                Matter = matter,
                Payload = payload,
            };
        }

        /// <summary>
        /// New budget shares per department (decision kind <c>budget</c>), in
        /// basis points in <see cref="Departments.All"/> order; <paramref name="nowShares"/>
        /// null when the budget is not shared out yet. Effect: the shares as
        /// <see cref="Departments.Format"/> writes them, and their sum.
        /// </summary>
        public static ProposalRequest BudgetShares(int sponsor, IReadOnlyList<int> nowShares, IReadOnlyList<int> shares, object payload)
        {
            int Delta(int d) => nowShares == null ? 0 : shares[d] - nowShares[d];
            long total = 0;
            foreach (int s in shares) total += s;
            var city = new int[Topics.Count];
            // More for transport shortens commutes; less for the departments altogether is felt in the services.
            city[(int)Topic.Commute] = Math.Max(-1_000, Math.Min(1_000, Delta(Departments.IndexOf(Departments.Transport)) / 2));
            int moreOrLess = 0;
            for (int d = 0; d < shares.Count; d++) moreOrLess += Delta(d);
            city[(int)Topic.Services] = Math.Max(-1_000, Math.Min(1_000, moreOrLess / 2));
            LocalText P(int d) => LocalText.Percent(d < shares.Count ? shares[d] : 0); // a value, written when shown (#1018)
            return new ProposalRequest
            {
                Kind = Decisions.Budget,
                // TRANSLATORS: A heading in the player requests. {0} is a value; {1} is a value; {2} is a value; {3} is a value
                Title = "Budget shares: roads {0}, transport {1}, utilities {2}, services {3}",
                TitleArgs = new object[] { P(0), P(1), P(2), P(3) },
                SponsorParty = sponsor,
                Stance = new Ideology(moreOrLess > 0 ? -20 : moreOrLess < 0 ? 20 : 0, 0, 0, 0),
                CityImpactBp = city,
                Effect = new ProposalEffect { Kind = Decisions.Budget, Target = Departments.Format(shares), Value = total },
                Matter = ProposalMatter.Budget(nowShares, shares),
                Payload = payload,
            };
        }

        /// <summary>
        /// New public transport fares (decision kind <c>fees</c>, as municipal
        /// fees are): the single ticket and the monthly pass. It has no
        /// <see cref="ProposalRequest.Effect"/>: the fares and zones are only in
        /// <paramref name="payload"/> (the player's command, kept by saved games).
        /// <paramref name="nowPassCents"/> is the pass now, which tells a rise from a cut when the ticket stays (-1: not known).
        /// </summary>
        public static ProposalRequest TransitFares(int sponsor, long nowSingleCents, long singleCents, long passCents, object payload, long nowPassCents = -1)
        {
            bool byPass = singleCents == nowSingleCents && nowPassCents >= 0;
            bool raise = byPass ? passCents > nowPassCents : singleCents > nowSingleCents;
            var city = new int[Topics.Count];
            city[(int)Topic.Commute] = raise ? -600 : 600;
            city[(int)Topic.Services] = raise ? 300 : -300;
            return new ProposalRequest
            {
                Kind = Decisions.Fees,
                // TRANSLATORS: A heading in the player requests. {0} is a value; {1} is a value
                Title = "Set public transport fares: a single ticket {0}, a monthly pass {1}",
                TitleArgs = new object[] { LocalText.Money(singleCents), LocalText.Money(passCents) },
                SponsorParty = sponsor,
                Stance = new Ideology(raise ? -30 : 30, 0, 0, 0),
                CityImpactBp = city,
                Matter = byPass ? ProposalMatter.Change("fares", nowPassCents, passCents) : ProposalMatter.Change("fares", nowSingleCents, singleCents),
                Payload = payload,
            };
        }

        /// <summary>
        /// A new transit line from a depot. It has no <see cref="ProposalRequest.Effect"/>:
        /// the line is only in <paramref name="payload"/>, which saved games keep
        /// when it is an <see cref="IProposalPayload"/> (the player's command is).
        /// <paramref name="stopsAt"/> tells it from other lines of the depot (<see cref="ProposalMatter.Line"/>).
        /// </summary>
        public static ProposalRequest TransitLine(int sponsor, int stops, MapPoint depot, object payload, IReadOnlyList<MapPoint> stopsAt = null)
        {
            var city = new int[Topics.Count];
            city[(int)Topic.Commute] = 1_000;
            city[(int)Topic.Pollution] = 300;
            return new ProposalRequest
            {
                Kind = Decisions.TransitLine,
                // TRANSLATORS: A heading in the player requests. {0} is a value
                Title = "Open a transit line with {0} stops",
                TitleArgs = new object[] { stops },
                HasLocation = true,
                Location = depot,
                SponsorParty = sponsor,
                Stance = new Ideology(-10, 30, 20, 0),
                CityImpactBp = city,
                Matter = ProposalMatter.Line(stopsAt),
                Payload = payload,
            };
        }

        /// <summary>A railway line with both ends beyond the map (issue #1414), with stops on it or none: as <see cref="TransitLine"/>, but one that does not call here does nothing for how people get about.</summary>
        public static ProposalRequest ThroughLine(int sponsor, int stops, MapPoint near, object payload)
        {
            ProposalRequest line = TransitLine(sponsor, stops, near, payload);
            if (stops > 0) return line;
            // TRANSLATORS: the title of a proposal to the town council: trains that cross the map from one edge to the other without calling at a station in it
            line.Title = "Open a railway line through the area, without stops";
            line.TitleArgs = null;
            line.CityImpactBp = new int[Topics.Count];
            return line;
        }

        /// <summary>
        /// A change to the land-use plan over an area (decision kind
        /// <c>land_use_plan_change</c>; courts can hear a challenge). The new
        /// class is English (<paramref name="useEnglish"/>, translated when shown),
        /// or null when the change puts back what was there (an undo). It has no
        /// <see cref="ProposalRequest.Effect"/>: the cells are only in
        /// <paramref name="payload"/> (the player's command, kept by saved games).
        /// The caller says where it pushes the town and what it does for the
        /// town and its neighbours. <paramref name="woodHectares"/>: standing woods in it that may be built on (issue #1823).
        /// </summary>
        public static ProposalRequest LandUsePlanChange(int sponsor, string useEnglish, double hectares, MapPoint location, int radiusM,
            Ideology stance, int[] cityImpactBp, int[] localImpactBp, bool contested, object payload, double woodHectares = 0)
        {
            bool woods = useEnglish != null && woodHectares >= 0.1;
            return new ProposalRequest
            {
                Kind = Decisions.LandUsePlanChange,
                // TRANSLATORS: "Change {1} of the land-use plan to {0}, {2} of it woods": A heading in the player requests. {0} is a land-use class; {1} is an area; {2} is the area of woods that may be built on
                // TRANSLATORS: "Change {1} of the land-use pla": A heading in the player requests. {0} is a value; {1} is a value | "Put back {1} of the land-use p": A heading in the player requests. {1} is a value
                Title = woods ? "Change {1} of the land-use plan to {0}, {2} of it woods" : useEnglish != null ? "Change {1} of the land-use plan to {0}" : "Put back {1} of the land-use plan as it was",
                TitleArgs = woods
                    ? new object[] { new LocalText(useEnglish), LocalText.Area(Math.Round(hectares * 10_000)), LocalText.Area(Math.Round(woodHectares * 10_000)) }
                    : new object[] { new LocalText(useEnglish ?? string.Empty), LocalText.Area(Math.Round(hectares * 10_000)) },
                HasLocation = true,
                Location = location,
                RadiusM = radiusM,
                SponsorParty = sponsor,
                Stance = stance,
                CityImpactBp = cityImpactBp ?? new int[Topics.Count],
                LocalImpactBp = localImpactBp ?? new int[Topics.Count],
                Contested = contested,
                Payload = payload,
            };
        }
    }

    public sealed class Petition
    {
        public long StartedDay;

        /// <summary>Signatures so far (electors).</summary>
        public long Signatures;

        /// <summary>Signatures needed for it to be delivered and debated.</summary>
        public long Needed;

        /// <summary>Signatures that force a local referendum, where the ruleset allows one.</summary>
        public long ForReferendum;

        public bool Delivered;

        /// <summary>The player's party started it.</summary>
        public bool ByPlayer;

        public int Protests;
        public long LastProtestDay = long.MinValue;
    }

    /// <summary>How an elected body or the town voted.</summary>
    public sealed class VoteRecord
    {
        public long Day;
        public string BodyId;
        public bool Referendum;
        public long For;
        public long Against;
        public long Abstain;

        /// <summary>Seats in the body, or electors for a referendum.</summary>
        public long Total;

        public bool Passed;

        /// <summary>A referendum most voted yes in, but too few of the electors voted for it to count (issue #1796, <see cref="IPoliticalRules.ReferendumMinTurnoutBp"/>).</summary>
        public bool TooFewVoted => Referendum && !Passed && For > Against;

        /// <summary>How each party voted, by party id (elected bodies only).</summary>
        public Vote[] ByParty = Array.Empty<Vote>();

        /// <summary>Why each party voted as it did, with its seats that day, by party id; empty for referendums and votes saved before it was recorded.</summary>
        public PartyBallot[] Ballots = Array.Empty<PartyBallot>();

        /// <summary>What moved the voters of a referendum (#829); null for a body's vote and a referendum saved before it was recorded.</summary>
        public ReferendumReasons Reasons;
    }

    /// <summary>
    /// What moved the voters of a referendum (issue #763, #829): the parts of
    /// their stances (<see cref="StanceParts"/>), summed over those who voted,
    /// each weighed by its electors, and how those near the proposal voted.
    /// </summary>
    public sealed class ReferendumReasons
    {
        /// <summary>Their views against the proposal's stance.</summary>
        public long Views;

        /// <summary>What it does for the whole town.</summary>
        public long Town;

        /// <summary>What it does to the streets near it.</summary>
        public long Street;

        /// <summary>The topic (<see cref="Topics.All"/> index) that weighed most for the side that won, or -1.</summary>
        public int Topic = -1;

        /// <summary>Electors near the proposal who voted, and those of them for it.</summary>
        public long NearVoted, NearFor;
    }

    /// <summary>A referendum's result in words (#829, <see cref="ReferendumReasons"/>).</summary>
    public static class ReferendumExplanation
    {
        /// <summary>What weighed most for the side that won, in the player's language; null when nothing is recorded.</summary>
        public static string Why(VoteRecord v)
        {
            ReferendumReasons r = v?.Reasons;
            if (v != null && v.TooFewVoted) return Translations.T("Most voted yes, but too few residents voted for it to count.");
            if (r == null) return null;
            int sign = v.Passed ? 1 : -1;
            string topic = r.Topic >= 0 && r.Topic < Topics.Count ? Translations.T(Topics.Name(Topics.All[r.Topic])) : null;
            var parts = new List<(long points, string text)>
            {
                (r.Views, v.Passed ? Translations.T("the proposal suits most voters' views") : Translations.T("the proposal goes against most voters' views")),
                (r.Town, topic == null
                    ? (v.Passed ? Translations.T("what it does for the whole town") : Translations.T("what it would do to the whole town"))
                    // TRANSLATORS: "what it does for the whole tow": A text in the referendum explanation. {0} is the topic | "what it would do to the whole ": A text in the referendum explanation. {0} is the topic
                    : (v.Passed ? Translations.T("what it does for the whole town, above all for {0}", topic) : Translations.T("what it would do to the whole town, above all to {0}", topic))),
                (r.Street, v.Passed ? Translations.T("those living near it wanted it") : Translations.T("those living near it were against it")),
            };
            string[] reasons = parts.Where(x => x.points * sign > 0).OrderByDescending(x => Math.Abs(x.points)).Take(2).Select(x => x.text).ToArray();
            if (reasons.Length == 0) return Translations.T("Nothing moved the voters much either way.");
            // TRANSLATORS: A text in the referendum explanation. {0} is the reasons; {1} is the reasons
            string joined = reasons.Length == 1 ? reasons[0] : Translations.T("{0}; {1}", reasons[0], reasons[1]);
            // TRANSLATORS: A text in the referendum explanation. {0} is the joined
            return Translations.T("What weighed most: {0}.", joined);
        }

        /// <summary>How those living near the proposal voted, in the player's language; null when none did or nothing is recorded.</summary>
        public static string Near(VoteRecord v)
        {
            ReferendumReasons r = v?.Reasons;
            if (r == null || r.NearVoted <= 0) return null;
            // TRANSLATORS: A text in the referendum explanation. {0} is the near voted; {1} is the near voted
            return Translations.T("Near it, {0} % voted for it ({1} voters).", r.NearFor * 100 / r.NearVoted, r.NearVoted);
        }
    }

    /// <summary>What settled a party's vote.</summary>
    public enum VoteBasis : byte
    {
        /// <summary>It weighed the proposal: the points of <see cref="PartyBallot"/> added up.</summary>
        Weighed,

        /// <summary>The player chose it.</summary>
        PlayersChoice,

        /// <summary>The player's party, on its own proposal.</summary>
        OwnProposal,

        /// <summary>No confidence: the mayor's own party.</summary>
        MayorsParty,

        /// <summary>No confidence: a partner standing by the mayor.</summary>
        PartnerStands,

        /// <summary>No confidence: a partner that has lost faith in the mayor's party abstains.</summary>
        PartnerDoubts,

        /// <summary>No confidence: the party that tabled it.</summary>
        Mover,

        /// <summary>No confidence: the mayor's approval is low.</summary>
        MayorUnpopular,

        /// <summary>No confidence: the opposition sees no ground for it.</summary>
        NoGround,
    }

    /// <summary>Where a party stood to the proposal's sponsor.</summary>
    public enum VoteLoyalty : byte
    {
        None,
        Sponsor,
        Partner,
        Opposition,
        MayorsPartyAgainstOthers,
    }

    /// <summary>One party's vote explained (issue #763). The points above 30 vote for, below -30 against, in between abstain.</summary>
    public struct PartyBallot
    {
        /// <summary>Its seats in the body that day.</summary>
        public int Seats;
        public VoteBasis Basis;

        /// <summary>How the proposal fits its programme.</summary>
        public int Programme;

        /// <summary>Whether its own voters, and a little the whole town, are for it or against it (issue #1790).</summary>
        public int Voters;

        /// <summary>The neighbours' opposition, when most are against.</summary>
        public int Neighbours;

        /// <summary>Loyalty to its own proposal, to the government or to the opposition.</summary>
        public int Government;
        public VoteLoyalty Loyalty;

        public int Score => Programme + Voters + Neighbours + Government;
    }

    /// <summary>Why a party voted as it did, in words.</summary>
    public static class VoteExplanation
    {
        /// <summary>The most reasons a weighed vote names.</summary>
        public const int MaxReasons = 2;

        /// <summary>The reason for the vote, in the player's language.</summary>
        public static string Why(in PartyBallot b, Vote vote)
        {
            switch (b.Basis)
            {
                case VoteBasis.PlayersChoice: return Translations.T("You chose this vote");
                case VoteBasis.OwnProposal: return Translations.T("It is their own proposal");
                case VoteBasis.MayorsParty: return Translations.T("The mayor is theirs");
                case VoteBasis.PartnerStands: return Translations.T("They stand by the mayor they govern with");
                case VoteBasis.PartnerDoubts: return Translations.T("They govern with the mayor but have lost trust in the mayor's party");
                case VoteBasis.Mover: return Translations.T("They tabled the motion");
                case VoteBasis.MayorUnpopular: return Translations.T("Too few residents approve of the mayor");
                case VoteBasis.NoGround: return Translations.T("They see no ground to remove the mayor");
            }

            // For: what spoke for it; against: what spoke against; abstaining: both.
            var factors = new List<(int points, string text)>();
            void Add(int points, string text)
            {
                if (points != 0 && (vote == Vote.Abstain || (points > 0) == (vote == Vote.For))) factors.Add((points, text));
            }

            Add(b.Government, LoyaltyReason(b.Loyalty));
            Add(b.Programme, b.Programme > 0 ? Translations.T("it fits their programme") : Translations.T("it goes against their programme"));
            Add(b.Voters, b.Voters > 0 ? Translations.T("more of their voters are for it than against") : Translations.T("more of their voters are against it than for"));
            Add(b.Neighbours, Translations.T("most of its neighbours are against it"));
            if (factors.Count == 0) return Translations.T("Nothing moved them either way");

            // The heaviest first; equal weights keep the order above.
            var ordered = factors.Select((f, i) => (f.points, f.text, i)).OrderByDescending(f => Math.Abs(f.points)).ThenBy(f => f.i)
                .Take(MaxReasons).Select(f => f.text).ToArray();
            // TRANSLATORS: A text in the vote explanation. {0} is the ordered; {1} is the ordered
            string joined = ordered.Length == 1 ? ordered[0] : Translations.T("{0}; {1}", ordered[0], ordered[1]);
            // TRANSLATORS: A text in the vote explanation. {0} is the joined
            return vote == Vote.Abstain ? Translations.T("Not enough either way: {0}", joined) : Capitalised(joined);
        }

        static string LoyaltyReason(VoteLoyalty loyalty)
        {
            switch (loyalty)
            {
                case VoteLoyalty.Sponsor: return Translations.T("it is their own proposal");
                case VoteLoyalty.Partner: return Translations.T("they govern with the mayor");
                case VoteLoyalty.MayorsPartyAgainstOthers: return Translations.T("the mayor's party is wary of others' proposals");
                default: return Translations.T("they are in opposition to the mayor");
            }
        }

        static string Capitalised(string s) => s.Length == 0 ? s : char.ToUpper(s[0], System.Globalization.CultureInfo.CurrentCulture) + s.Substring(1);
    }

    /// <summary>
    /// A decision on its way through politics: consultation, the state's
    /// opinion, a vote or a referendum, then a possible court challenge.
    /// </summary>
    public sealed class Proposal
    {
        public int Id;
        public string Kind;
        public LocalText Title;
        public long CostCents;
        public bool HasLocation;
        public MapPoint Location;
        public int RadiusM;
        public int[] LocalImpactBp = new int[Topics.Count];
        public int[] CityImpactBp = new int[Topics.Count];
        public Ideology Stance;
        public bool Contested;
        public ProposalEffect Effect;

        /// <summary>See <see cref="ProposalRequest.Payload"/>; null after a load when it could not be saved or read back.</summary>
        public object Payload;
        public int SponsorParty;

        /// <summary>See <see cref="ProposalRequest.Matter"/>.</summary>
        public ProposalMatter Matter;

        public ApprovalRule Rule;
        public ProposalStage Stage;
        public long SubmittedDay;
        public long StageEndsDay;

        /// <summary>Did the player choose a referendum instead of the vote, or did a petition force one.</summary>
        public bool GoesToReferendum;

        /// <summary>The national government's opinion, when one was needed: +1 favourable, -1 unfavourable, 0 none.</summary>
        public int StateOpinion;

        /// <summary>The region's opinion (issue #1408), when one was needed: +1 favourable, -1 unfavourable, 0 none.</summary>
        public int RegionOpinion;

        /// <summary>In the opinion stage (<see cref="ProposalStage.StateOpinion"/>), waiting for the region's rather than the state's (issue #1408).</summary>
        public bool AwaitsRegion => Stage == ProposalStage.StateOpinion && Rule.RegionOpinion && RegionOpinion == 0;

        public Petition Petition;
        public VoteRecord Vote;

        /// <summary>Electors near it who oppose it, at the last count.</summary>
        public long LocalOpposed;

        /// <summary>Electors near it, at the last count.</summary>
        public long LocalElectors;

        /// <summary>Electors town-wide for and against, at the last count.</summary>
        public long CityFor;
        public long CityAgainst;

        /// <summary>How many more electors are for, and against, in that count because of their interest groups (issue #756; fewer when negative). Not saved: 0 until the next day's count.</summary>
        public long GroupsFor, GroupsAgainst;

        /// <summary>The same count by the party each household would vote for (issue #1790), by party id: for, against and all its electors. Not saved: null until the next count.</summary>
        internal long[] VotersFor, VotersAgainst, VotersOf;

        /// <summary>The side each interest group took at the last count (issue #756), by group id: 1 for, -1 against; one with no side is not listed. Counted again each day, not saved.</summary>
        public readonly System.Collections.Generic.SortedDictionary<int, int> GroupSides = new System.Collections.Generic.SortedDictionary<int, int>();

        /// <summary>The side an interest group took: 1 for, -1 against, 0 none (or no group).</summary>
        public int SideOf(InterestGroup g) => g != null && GroupSides.TryGetValue(g.Id, out int side) ? side : 0;

        /// <summary>The day it was enacted, rejected or struck down.</summary>
        public long SettledDay;

        /// <summary>The player's party's vote, when the player chose one.</summary>
        public Vote? PlayerVote;

        /// <summary>Days it was held up by petitions, protests and courts.</summary>
        public int DelayDays;

        public bool IsOpen => Stage < ProposalStage.Enacted;

        public bool Settled => !IsOpen;

        public int LocalOppositionBp => LocalElectors == 0 ? 0 : (int)(LocalOpposed * 10_000 / LocalElectors);

        public override string ToString() => $"#{Id} {Title} ({Kind}, {Stage})";
    }
}
