using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    // Lobbying the state, and the state's budget (issue #325).
    //
    // The state's roads, railways and co-funding are not the municipality's
    // to decide: the mayor asks for them (a LobbyRequest) and the national
    // government decides once a quarter, out of the money it set aside for
    // the municipality this year (StateBudget). It funds the requests it
    // agrees with most while the money lasts; what it agrees with too little
    // it turns down, and what it never finds money for is shelved after two
    // years. Everything is integer arithmetic on saved state, so the same
    // game decides the same way on every machine.
    //
    // Big transport (issue #887: railways, and the depots, stations, lines and
    // airports of trams, metros, monorails and planes) costs many times what a
    // town or the state's yearly money for it could pay: the state pays it from
    // its national transport programme instead, a far larger yearly sum of its
    // own (StateBudget.Programme*), granted by the same review.

    /// <summary>What the municipality asks the state for.</summary>
    public enum LobbyKind : byte
    {
        /// <summary>A road or railway of the state's, drawn by the player; the state builds it (the request's payload) when it grants it.</summary>
        Works,

        /// <summary>
        /// State co-funding of the municipality's own projects of one kind
        /// (a project tag: roads, transit, water...): granted, the money is
        /// paid at once as a grant that is clawed back unless the whole
        /// project is reported spent within two years.
        /// </summary>
        Funding,

        /// <summary>
        /// A public service building the state runs (a hospital, a police
        /// station, a court; issue #579), at a place the mayor names; the state
        /// builds it (the request's payload) and runs it when it grants it.
        /// </summary>
        Service,

        /// <summary>
        /// A power line (or another line of a layer) the ruleset gives the
        /// state (the transmission grid; issue #579), drawn by the mayor; the
        /// state builds it (the request's payload) when it grants it.
        /// </summary>
        Grid,

        /// <summary>
        /// Big transport the national transport programme pays (issue #887): a
        /// depot, station, line or airport of the city's or the state's, at the
        /// place the mayor drew; the state pays it (less the city's offered
        /// share) and it is built (the request's payload) when it grants it.
        /// </summary>
        Transport,

        /// <summary>
        /// A line of trains the state runs on its railways (issue #893), between stations of the state's the mayor
        /// names, of a kind of line and at a frequency asked for: granted, the national operator opens it (the
        /// request's payload), buys its trains, pays to run them and keeps the fares. Paid from the national
        /// transport programme. A change to the stops or the frequency is a new request of this kind.
        /// </summary>
        Line,
    }

    public enum LobbyStage : byte
    {
        /// <summary>Waiting for the state's next review.</summary>
        Waiting,
        Granted,
        Refused,
        Withdrawn,

        /// <summary>A project of the state's own, announced: it goes ahead after the notice unless the city's objection makes the state drop it (issue #579).</summary>
        Announced,
    }

    /// <summary>
    /// How a request stands, as the interface shows it (issue #829): the
    /// stage, with a granted request's works told apart (not started yet,
    /// under way, done) and a state project's objection.
    /// </summary>
    public enum LobbyProgress : byte
    {
        /// <summary>Waiting for the state's review.</summary>
        Asked,

        /// <summary>Granted; the state's works have not started (or could not: the timeline says why).</summary>
        Accepted,

        /// <summary>Granted, and the state's works are under way.</summary>
        Building,

        /// <summary>Granted and built (co-funding: paid).</summary>
        Built,

        Refused,
        Withdrawn,

        /// <summary>A project of the state's own, announced.</summary>
        Planned,

        /// <summary>A project of the state's own the city objected to.</summary>
        Objected,
    }

    /// <summary>What a lobbying request asks for, before it is made.</summary>
    public sealed class LobbySpec
    {
        public LobbyKind Kind;
        public LocalText Title;

        /// <summary>Works: the preset (road or track) asked for; Funding: the project tag the money is for.</summary>
        public string Target;

        /// <summary>Works: what the works are expected to cost; Funding: what the state is asked to pay. In cents.</summary>
        public long CostCents;

        /// <summary>
        /// Works: the share of the cost the city offers to pay itself (paid when
        /// granted); Funding: the city's own share of the whole project (spent
        /// on top of the state's money). In basis points.
        /// </summary>
        public int CityShareBp;

        /// <summary>The city pays all of it, over the most a mayor may offer (<see cref="CityShareBp"/> is not read): the replanting fee of a woodland permit (issue #692).</summary>
        public bool CityPaysAll;

        /// <summary>What the request stands for, for the national government's line (null: the kind's usual stance).</summary>
        public Ideology? Stance;

        public bool HasLocation;
        public MapPoint Location;

        /// <summary>What the requester carries out when the state grants it; saved while waiting when it is an <see cref="IProposalPayload"/>.</summary>
        public object Payload;
    }

    /// <summary>A request to the state, and how it stands.</summary>
    public sealed class LobbyRequest
    {
        public int Id { get; internal set; }
        public LobbyKind Kind { get; internal set; }
        public LocalText Title { get; internal set; }
        public string Target { get; internal set; }
        public long CostCents { get; internal set; }
        public int CityShareBp { get; internal set; }
        public Ideology Stance { get; internal set; }
        public bool HasLocation { get; internal set; }
        public MapPoint Location { get; internal set; }
        public LobbyStage Stage { get; internal set; }
        public long SubmittedDay { get; internal set; }
        public long DecidedDay { get; internal set; }

        /// <summary>Meetings the mayor has had with the government about it (the first three count).</summary>
        public int Meetings { get; internal set; }
        public long LastMeetingDay { get; internal set; } = long.MinValue;

        /// <summary>How the state rated it at its last review (0 or more is worth funding).</summary>
        public int LastScore { get; internal set; }

        /// <summary>What to carry out when granted (a command); null after a load when its reader is gone.</summary>
        public object Payload { get; set; }

        public bool IsWaiting => Stage == LobbyStage.Waiting;

        /// <summary>
        /// The person who answers it for the state (issue #1413: the minister
        /// of its sector, else the head of government), or
        /// <see cref="GovernanceActors.Ai"/> when the state's review decides it
        /// as always. Saved while it waits.
        /// </summary>
        public int AnsweredBy { get; internal set; } = GovernanceActors.Ai;

        /// <summary>A project of the state's own initiative, not the city's request (issue #579).</summary>
        public bool FromState { get; internal set; }

        /// <summary>The city objected to it (a project of the state's).</summary>
        public bool Objected { get; internal set; }

        /// <summary>What the state really spent on it once built, cents, or 0 (issue #579).</summary>
        public long SpentCents { get; internal set; }

        /// <summary>A line of the state's (<see cref="LobbyKind.Line"/>, issue #893): the number of the line the national operator runs for it once granted, else 0.</summary>
        public int LineNumber { get; internal set; }

        /// <summary>The state's works for it are under way (issue #829): from when they start until <see cref="WorksEndDay"/>.</summary>
        public bool WorksUnderWay { get; internal set; }

        /// <summary>The day the state's works for it end, while <see cref="WorksUnderWay"/>.</summary>
        public long WorksEndDay { get; internal set; }

        /// <summary>Nobody pays anything for it: a permit, whose request is held at a cent because every request has a price.</summary>
        public bool IsFree => CostCents <= 1;

        /// <summary>What the city pays itself when the state grants it: its offered share of works; nothing up front for co-funding.</summary>
        public long CityShareCents => Kind == LobbyKind.Funding ? 0 : CostCents * CityShareBp / 10_000;

        /// <summary>What the state's budget gives for it.</summary>
        public long StateShareCents => CostCents - CityShareCents;

        /// <summary>Whether the national transport programme pays it rather than the state's yearly money for the town (issue #887).</summary>
        public bool FromProgramme => PoliticsWorld.PaidByProgramme(Kind, Target);

        /// <summary>Whether it is a national project (#1665), which the state weighs by its politics and pays outside the town's yearly money.</summary>
        public bool NationalProject => PoliticsWorld.IsNationalProject(Kind, Target);
    }

    /// <summary>
    /// What the national government sets aside each year for investment in
    /// the municipality (its roads and railways, co-funding): set on
    /// 1 January from the size of the town and the government's line, and
    /// again when a new government takes office (never below what it has
    /// already granted). What is left at the end of the year is not carried over.
    /// </summary>
    public sealed class StateBudget
    {
        /// <summary>The calendar year the budget is for; 0 before the first is set.</summary>
        public int Year { get; internal set; }

        /// <summary>This year's money for the municipality, in cents.</summary>
        public long YearCents { get; internal set; }

        /// <summary>Granted to requests this year, in cents.</summary>
        public long GrantedCents { get; internal set; }

        /// <summary>Granted to requests in every year, in cents.</summary>
        public long GrantedTotalCents { get; internal set; }

        public long LeftCents => Math.Max(0, YearCents - GrantedCents);

        /// <summary>This year's money of the national transport programme for the municipality's big transport (issue #887), in cents.</summary>
        public long ProgrammeYearCents { get; internal set; }

        /// <summary>Granted from the programme this year, in cents.</summary>
        public long ProgrammeGrantedCents { get; internal set; }

        /// <summary>Granted from the programme in every year, in cents.</summary>
        public long ProgrammeGrantedTotalCents { get; internal set; }

        public long ProgrammeLeftCents => Math.Max(0, ProgrammeYearCents - ProgrammeGrantedCents);

        /// <summary>Base of the programme's yearly money, in cents (300 million): enough for a metro or a monorail in a year or two.</summary>
        public const long ProgrammeBaseCents = 30_000_000_000;

        /// <summary>Base of the yearly budget, in cents (4 million).</summary>
        public const long BaseCents = 400_000_000;

        /// <summary>The yearly budget grows by this per elector, in cents (1 500).</summary>
        public const long PerElectorCents = 150_000;

        /// <summary>
        /// The year's budget for a town of <paramref name="electors"/> under a
        /// government that stands at <paramref name="national"/>: a base and an
        /// amount per elector, more for a government keen on growth or public
        /// spending (economy towards services), less for a low-tax one. From
        /// half to one and a half times the base.
        /// </summary>
        public static long For(Ideology national, long electors)
        {
            int factorBp = PMath.Clamp(10_000 + national.Growth * 30 - national.Economy * 20, 5_000, 15_000);
            return (BaseCents + PerElectorCents * Math.Max(0, electors)) / 10_000 * factorBp;
        }

        /// <summary>
        /// The national transport programme's money this year under a government
        /// that stands at <paramref name="national"/>: the base, more for one keen
        /// on growth or public spending, less for a low-tax one, from half to one
        /// and a half times it. A national sum: not the town's size.
        /// </summary>
        public static long ProgrammeFor(Ideology national)
        {
            int factorBp = PMath.Clamp(10_000 + national.Growth * 30 - national.Economy * 20, 5_000, 15_000);
            return ProgrammeBaseCents / 10_000 * factorBp;
        }
    }

    public sealed partial class PoliticsWorld
    {
        /// <summary>Days a request waits before the state looks at it.</summary>
        public const int LobbyReviewDays = 30;

        /// <summary>Days after which a request the state never found money for is shelved.</summary>
        public const int LobbyShelfDays = 730;

        /// <summary>Requests that may wait at once.</summary>
        public const int MaxWaitingLobbies = 5;

        /// <summary>Days between two meetings about the same request.</summary>
        public const int LobbyMeetingDays = 30;

        /// <summary>Meetings about one request that still help.</summary>
        public const int LobbyMeetingsCounted = 3;

        /// <summary>The least share of a co-funded project the city must pay itself (15 %).</summary>
        public const int MinFundingShareBp = 1_500;

        /// <summary>Months after a grant of co-funding in which the whole project must be reported spent.</summary>
        public const int FundingDeadlineMonths = 24;

        readonly List<LobbyRequest> m_Lobbies = new List<LobbyRequest>();
        int m_NextLobbyId = 1;

        /// <summary>Every request made to the state, oldest first.</summary>
        public IReadOnlyList<LobbyRequest> Lobbies => m_Lobbies;

        /// <summary>
        /// What the state tab lists, still open first and then the newest: the city's requests, or the state's own
        /// projects (<paramref name="fromState"/>, issue #1796), open or decided in the past year.
        /// </summary>
        public IEnumerable<LobbyRequest> ListedLobbies(bool fromState)
        {
            bool Open(LobbyRequest r) => r.IsWaiting || r.Stage == LobbyStage.Announced;
            return m_Lobbies.Where(r => r.FromState == fromState && (Open(r) || Day - r.DecidedDay <= 365)).OrderByDescending(Open).ThenByDescending(r => r.SubmittedDay);
        }

        public LobbyRequest Lobby(int id) => m_Lobbies.FirstOrDefault(r => r.Id == id);

        /// <summary>
        /// Whether the national transport programme pays a request (issue #887):
        /// big transport, the state's railways (works on a rail track preset) and
        /// the lines it runs on them (issue #893). Roads, services, the grid and
        /// co-funding stay on the yearly money.
        /// </summary>
        public static bool PaidByProgramme(LobbyKind kind, string target) =>
            kind == LobbyKind.Transport || kind == LobbyKind.Line ||
            (kind == LobbyKind.Works && target != null && target.IndexOf("rail", StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>What a request for a real landmark of the state's is for (<see cref="LobbySpec.Target"/>, #1665): one that carries the state's roads.</summary>
        public const string LandmarkTarget = "landmark";

        /// <summary>As <see cref="LandmarkTarget"/>, for a landmark that carries the state's railways: the minister of the railways answers it.</summary>
        public const string LandmarkRailTarget = "landmark-rail";

        /// <summary>
        /// Whether a request is a national project (#1665): a real landmark of the state's (a bridge on its motorway),
        /// which the mayor asks the state to build. The state weighs it by its politics alone, and its share does not
        /// come out of the town's yearly money or the programme's, so its size never keeps it from being granted.
        /// </summary>
        public static bool IsNationalProject(LobbyKind kind, string target) =>
            kind == LobbyKind.Works && (target == LandmarkTarget || target == LandmarkRailTarget);

        /// <summary>What is left this year of the money that pays a request: the programme's or the yearly money for the town; no end of it for a national project.</summary>
        public long MoneyLeftFor(LobbyRequest r) =>
            r.NationalProject ? long.MaxValue : r.FromProgramme ? National.Budget.ProgrammeLeftCents : National.Budget.LeftCents;

        /// <summary>This year's whole sum of the money that pays a request.</summary>
        long MoneyYearFor(LobbyRequest r) => r.FromProgramme ? National.Budget.ProgrammeYearCents : National.Budget.YearCents;

        /// <summary>Books <paramref name="cents"/> (less, when negative) against the money that pays a request.</summary>
        void Charge(LobbyRequest r, long cents)
        {
            StateBudget b = National.Budget;
            if (r.NationalProject)
            {
                // Not the town's yearly money (#1665): only the sum of every year counts it.
                if (r.FromProgramme) b.ProgrammeGrantedTotalCents = Math.Max(0, b.ProgrammeGrantedTotalCents + cents);
                else b.GrantedTotalCents = Math.Max(0, b.GrantedTotalCents + cents);
                return;
            }

            if (r.FromProgramme)
            {
                b.ProgrammeGrantedCents = Math.Max(0, b.ProgrammeGrantedCents + cents);
                b.ProgrammeGrantedTotalCents = Math.Max(0, b.ProgrammeGrantedTotalCents + cents);
            }
            else
            {
                b.GrantedCents = Math.Max(0, b.GrantedCents + cents);
                b.GrantedTotalCents = Math.Max(0, b.GrantedTotalCents + cents);
            }
        }

        /// <summary>Raised when the state grants a request: the requester carries out its payload, pays the city's share and books co-funding.</summary>
        public event Action<LobbyRequest> LobbyGranted;

        /// <summary>What a mayor's meeting with the government costs the mayor's party, in cents: 10 cents an elector, at least 100.</summary>
        public long LobbyMeetingCostCents => Math.Max(10_000, Electorate.Electors * 10);

        /// <summary>The project tags the state co-funds (<see cref="ProjectTags"/>), in the order the panel offers them.</summary>
        public static readonly IReadOnlyList<string> FundingTags = new[]
        {
            ProjectTags.Roads, ProjectTags.Transit, ProjectTags.Transport, ProjectTags.Water, ProjectTags.Utilities, ProjectTags.SocialHousing,
        };

        /// <summary>The name of state co-funding for a project tag, in English (translate with Translations.T).</summary>
        public static string FundingName(string tag)
        {
            switch (tag)
            {
                case ProjectTags.Roads: return Translations.Mark("State co-funding for roads");
                case ProjectTags.Transit: return Translations.Mark("State co-funding for public transport");
                case ProjectTags.Transport: return Translations.Mark("State co-funding for car parks, depots and stops");
                case ProjectTags.Water: return Translations.Mark("State co-funding for water and sewers");
                case ProjectTags.Utilities: return Translations.Mark("State co-funding for utilities");
                case ProjectTags.SocialHousing: return Translations.Mark("State co-funding for social housing");
                // TRANSLATORS: A name or label in the politics world. Short text: keep the translation short too
                default: return Translations.Mark("State co-funding");
            }
        }

        /// <summary>The usual stance of a request: works for growth, co-funding by what it is for.</summary>
        public static Ideology LobbyStance(LobbyKind kind, string target)
        {
            if (kind == LobbyKind.Grid)
            {
                return new Ideology(-10, -10, 40, 0);   // the grid: growth, a little against the environment
            }

            if (kind == LobbyKind.Service)
            {
                return new Ideology(-30, 0, 20, 10);   // public services, paid by the state
            }

            if (kind == LobbyKind.Transport || kind == LobbyKind.Line)
            {
                return new Ideology(-20, 40, 30, 0);   // as public transport's co-funding
            }

            if (kind == LobbyKind.Works)
            {
                return target != null && target.IndexOf("rail", StringComparison.OrdinalIgnoreCase) >= 0
                    ? new Ideology(-10, 30, 40, 0)
                    : new Ideology(0, -20, 60, 0);
            }

            switch (target)
            {
                case "roads": return new Ideology(0, -20, 50, 0);
                case "transit": return new Ideology(-20, 40, 30, 0);
                case "water": return new Ideology(-20, 30, 10, 0);
                case "utilities": return new Ideology(0, 0, 40, 0);
                case "social_housing": return new Ideology(-50, 0, 10, 20);
                default: return new Ideology(-30, 0, 30, 0);
            }
        }

        /// <summary>
        /// The mayor asks the state for something. Returns the request, or null
        /// with <paramref name="refusal"/> in English. Out of office the player
        /// cannot lobby (the mayor's office does). In god mode the request goes
        /// to the person answering for its sector (<see cref="AnswererOf"/>:
        /// the minister, else the head of government); with none but the
        /// town's own head, it is granted at once.
        /// </summary>
        public LobbyRequest RequestFromState(LobbySpec spec, out string refusal) => RequestFromState(spec, false, out refusal);

        /// <summary>
        /// As <see cref="RequestFromState(LobbySpec, out string)"/>; with
        /// <paramref name="aiMayor"/>, the AI mayor's office asks (issue #579):
        /// only while the AI holds the mayor's office.
        /// </summary>
        public LobbyRequest RequestFromState(LobbySpec spec, bool aiMayor, out string refusal)
        {
            refusal = null;
            if (aiMayor && PlayerIsMayor)
            {
                refusal = Translations.Mark("Only the mayor's office lobbies the state.");
                return null;
            }

            if (spec == null || spec.CostCents <= 0)
            {
                refusal = Translations.Mark("There is nothing to ask for.");
                return null;
            }

            if (!aiMayor && !PlayerIsMayor && !AnyoneActsAsState)
            {
                refusal = Translations.Mark("Only the mayor's office lobbies the state.");
                return null;
            }

            if (!spec.CityPaysAll && (spec.CityShareBp < 0 || spec.CityShareBp > 9_000))
            {
                refusal = Translations.Mark("The city's share runs from 0 to 90 %.");
                return null;
            }

            if (spec.Kind == LobbyKind.Funding)
            {
                if (spec.CityShareBp < MinFundingShareBp)
                {
                    refusal = Translations.Mark("The state co-funds projects the city pays at least 15 % of.");
                    return null;
                }

                if (m_Lobbies.Any(r => r.IsWaiting && r.Kind == LobbyKind.Funding && r.Target == spec.Target))
                {
                    refusal = Translations.Mark("The state already has a request for this.");
                    return null;
                }
            }

            if (m_Lobbies.Count(r => r.IsWaiting) >= MaxWaitingLobbies)
            {
                refusal = Translations.Mark("The state already has five requests from us; wait for its answers.");
                return null;
            }

            var r = new LobbyRequest
            {
                Id = m_NextLobbyId++,
                Kind = spec.Kind,
                // TRANSLATORS: "State co-funding": A heading in the politics world. Short text: keep the translation short too | "Big transport": A heading in the politics world. Short text: keep the translation short too | "State works": A heading in the politics world. Short text: keep the translation short too
                Title = spec.Title.IsEmpty ? new LocalText(spec.Kind == LobbyKind.Funding ? "State co-funding" : spec.Kind == LobbyKind.Service ? "A state service" : spec.Kind == LobbyKind.Grid ? "A line of the state's grid" : spec.Kind == LobbyKind.Transport ? "Big transport" : spec.Kind == LobbyKind.Line ? "A line of the state's" : "State works") : spec.Title,
                Target = spec.Target,
                CostCents = spec.CostCents,
                CityShareBp = spec.CityPaysAll ? 10_000 : spec.CityShareBp,
                Stance = spec.Stance ?? LobbyStance(spec.Kind, spec.Target),
                HasLocation = spec.HasLocation,
                Location = spec.Location,
                Stage = LobbyStage.Waiting,
                SubmittedDay = Day,
                Payload = spec.Payload,
            };
            m_Lobbies.Add(r);
            int answerer = AnyoneActsAsState ? StateRoles.AnswererFor(StatePermissionOf(r.Kind, r.Target)) : GovernanceActors.Ai;
            if (StateGrantsRequests || (AnyoneActsAsState && answerer == GovernanceActors.Ai))
            {
                // The state's favour, or god mode with nobody but the town's own head to answer (issue #1413):
                // granted at once, outside the normal process (and its budget's limit).
                Grant(r, quiet: AnyoneActsAsState);
                return r;
            }

            // God mode: the minister of the sector (else the head of government) answers it (issue #1413).
            r.AnsweredBy = answerer;

            // The request's title stands after a colon: it is a card's title, with a capital, in every language (#2116).
            // TRANSLATORS: A news heading. {0} is what the mayor asks the state for, as the title of its card, such as "A roundabout"
            Publish(NewsKind.National, "The mayor's request to the state: {0}", MayorPartyId, 300, 1, location: r.HasLocation ? r.Location : (MapPoint?)null,
                radius: r.HasLocation ? 1_500 : 0, args: r.Title);
            return r;
        }

        /// <summary>
        /// The mayor meets the government about a waiting request, paid from the
        /// mayor's party funds (<see cref="LobbyMeetingCostCents"/>): once a
        /// month, and the first three meetings raise its standing.
        /// </summary>
        public bool MeetAboutLobby(int id, out string refusal)
        {
            refusal = null;
            LobbyRequest r = Lobby(id);
            if (r == null || !r.IsWaiting)
            {
                refusal = Translations.Mark("The state has already answered.");
                return false;
            }

            if (!PlayerIsMayor)
            {
                refusal = Translations.Mark("Only the mayor's office lobbies the state.");
                return false;
            }

            if (r.LastMeetingDay != long.MinValue && Day - r.LastMeetingDay < LobbyMeetingDays)
            {
                refusal = Translations.Mark("The minister will not see us again so soon.");
                return false;
            }

            long cost = LobbyMeetingCostCents;
            if (PlayerParty.FundsCents < cost)
            {
                refusal = Translations.Mark("The party cannot pay for the trip.");
                return false;
            }

            PlayerParty.FundsCents -= cost;
            r.Meetings++;
            r.LastMeetingDay = Day;
            return true;
        }

        /// <summary>The mayor takes back a waiting request.</summary>
        public bool WithdrawLobby(int id)
        {
            LobbyRequest r = Lobby(id);
            if (r == null || !r.IsWaiting || !PlayerIsMayor)
            {
                return false;
            }

            r.Stage = LobbyStage.Withdrawn;
            r.DecidedDay = Day;
            r.Payload = null;
            r.AnsweredBy = GovernanceActors.Ai;
            return true;
        }

        // ---------- the state's people answer (issue #1413) ----------

        /// <summary>
        /// The state's permission for the sector a request is in, which says
        /// which minister answers it: the railways and big transport are
        /// <c>state.rail</c>, other works <c>state.roads</c>, the state's
        /// telecom lines and stations <c>state.telecom</c>, the rest of its
        /// grid <c>state.grid</c>; services and co-funding are the head of
        /// government's (<c>state.services</c>, <c>state.taxes</c>).
        /// </summary>
        public static string StatePermissionOf(LobbyKind kind, string target)
        {
            switch (kind)
            {
                case LobbyKind.Works:
                    return PaidByProgramme(kind, target) ? Permissions.StateRail : Permissions.StateRoads;
                case LobbyKind.Transport:
                case LobbyKind.Line:
                    return Permissions.StateRail;
                case LobbyKind.Grid:
                    return IsTelecom(target) ? Permissions.StateTelecom : Permissions.StateGrid;
                case LobbyKind.Service:
                    return Permissions.StateServices;
                default:
                    return Permissions.StateTaxes;
            }
        }

        /// <summary>A line or station of the state's that is telecoms (its backbone, access or radio layer in the catalogue), not the power grid.</summary>
        static bool IsTelecom(string target)
        {
            if (string.IsNullOrEmpty(target))
            {
                return false;
            }

            Utilities.UtilityLayer? layer = Utilities.UtilityCatalog.Facility(target)?.Layer ?? Utilities.UtilityCatalog.Line(target)?.Layer;
            return layer == Utilities.UtilityLayer.TelecomBackbone || layer == Utilities.UtilityLayer.TelecomAccess || layer == Utilities.UtilityLayer.TelecomRadio;
        }

        /// <summary>
        /// Who answers a waiting request for the state (issue #1413): the
        /// person it went to while they still act as the state, else whoever
        /// answers for its sector now; <see cref="GovernanceActors.Ai"/> when
        /// the state's review decides it (no person, or a project of the
        /// state's own).
        /// </summary>
        public int AnswererOf(LobbyRequest r)
        {
            if (r == null || !r.IsWaiting || r.FromState || !GovernanceActors.IsHuman(r.AnsweredBy))
            {
                return GovernanceActors.Ai;
            }

            if (ActsAsState(r.AnsweredBy))
            {
                return r.AnsweredBy;
            }

            return StateRoles?.AnswererFor(StatePermissionOf(r.Kind, r.Target)) ?? GovernanceActors.Ai;
        }

        /// <summary>
        /// Who a waiting request waits for, in English with the person's name
        /// (translate with <see cref="Translations.T(string, object[])"/>
        /// and <see cref="LobbyWaitArgs"/>): the person answering for the state
        /// (issue #1413), else the state's quarterly review.
        /// </summary>
        public string LobbyWaitsFor(LobbyRequest r) =>
            GovernanceActors.IsHuman(AnswererOf(r))
                // TRANSLATORS: A text in the politics world. {0} is the player who answers the request for the state (a minister or the head of government)
                ? Translations.Mark("Asked: waiting for {0} to answer for the state.")
                : LobbyStatus(r);

        /// <summary>The arguments of <see cref="LobbyWaitsFor"/>: the answering person's name, or none.</summary>
        public object[] LobbyWaitArgs(LobbyRequest r)
        {
            int answerer = AnswererOf(r);
            return GovernanceActors.IsHuman(answerer) ? new object[] { PlayerNames.Of(answerer) } : System.Array.Empty<object>();
        }

        /// <summary>The waiting requests <paramref name="player"/> answers for the state, oldest first.</summary>
        public IEnumerable<LobbyRequest> RequestsFor(int player) => m_Lobbies.Where(r => GovernanceActors.IsHuman(player) && AnswererOf(r) == player);

        /// <summary>
        /// The person answering a request for the state grants it (the state
        /// pays its share, as its review would) or turns it down (issue
        /// #1413). Only the one it is for (<see cref="AnswererOf"/>), or the
        /// rules; the town hears the answer as from the state's review.
        /// </summary>
        public bool AnswerLobby(int id, bool grant, int player, out string refusal)
        {
            refusal = null;
            LobbyRequest r = Lobby(id);
            if (r == null || !r.IsWaiting)
            {
                refusal = Translations.Mark("The state has already answered.");
                return false;
            }

            int answerer = AnswererOf(r);
            if (player != GovernanceActors.Rules && (answerer == GovernanceActors.Ai || answerer != player))
            {
                refusal = Translations.Mark("Another minister answers this request.");
                return false;
            }

            if (grant)
            {
                Grant(r);
            }
            else
            {
                // TRANSLATORS: A text in the politics world. {0} is a value
                TurnDown(r, "Turned down by the state: {0}");
            }

            return true;
        }

        /// <summary>
        /// How the state rates a request now: how much the government agrees
        /// with what it stands for and with the mayor's party, the mayor's
        /// meetings, the share the city pays, how popular the mayor is, how long
        /// it has waited, less how much of the year's budget it would take (the
        /// national transport programme's counts half as much).
        /// </summary>
        public int LobbyScore(LobbyRequest r)
        {
            int score = National.Ideology.Agreement(r.Stance);
            Party mayor = MayorParty;
            if (mayor != null)
            {
                score += National.Ideology.Agreement(mayor.Ideology) / 8;
            }

            score += Math.Min(r.Meetings, LobbyMeetingsCounted) * 12;
            score += r.CityShareBp / 200;
            score += (ApprovalBp - 5_000) / 250;
            score += (int)Math.Min(40, (Day - r.SubmittedDay) / 91 * 5);
            long year = Math.Max(1, MoneyYearFor(r));

            // Half a point for each hundredth of the town's yearly money; a quarter for the national transport
            // programme's, which is there for works that each take a good part of it (#887). A national project
            // is not paid from either, so its size takes nothing off (#1665).
            if (!r.NationalProject) score -= (int)Math.Min(200, r.StateShareCents * 100 / year / (r.FromProgramme ? 4 : 2));
            return score;
        }

        /// <summary>Sets the state's budget for a new year, or the rest of it for a new government.</summary>
        void SetStateBudget(int year)
        {
            StateBudget b = National.Budget;
            if (b.Year != year)
            {
                b.Year = year;
                b.GrantedCents = 0;
                b.ProgrammeGrantedCents = 0;
            }

            b.YearCents = Math.Max(b.GrantedCents, StateBudget.For(National.Ideology, Electorate.Electors));
            SetProgrammeBudget();
        }

        /// <summary>Sets the national transport programme's money for the year from the government's line (never below what it has granted).</summary>
        internal void SetProgrammeBudget()
        {
            StateBudget b = National.Budget;
            b.ProgrammeYearCents = Math.Max(b.ProgrammeGrantedCents, StateBudget.ProgrammeFor(National.Ideology));
        }

        /// <summary>Each day: a new year's budget on its first day (or the first day played), the review each quarter.</summary>
        void StepLobbying(int year, int month, int dom)
        {
            if (National.Budget.Year != year)
            {
                SetStateBudget(year);
            }

            if (dom == 1 && (month - 1) % 3 == 0)
            {
                ReviewLobbies();
            }

            // The state's works that end today are done (issue #829).
            foreach (LobbyRequest r in m_Lobbies)
            {
                if (r.WorksUnderWay && Day >= r.WorksEndDay) r.WorksUnderWay = false;
            }

            DecideStateProjects();
        }

        // ---------- what the interface shows of a request (issue #608) ----------

        /// <summary>Days a decided request is still shown where it was asked for.</summary>
        public const int LobbyShownDays = 365;

        /// <summary>
        /// The city's newest request of a kind for a target within <paramref name="withinM"/> of a spot, not
        /// withdrawn, or null: how a tool tells that the line or place drawn has been asked for.
        /// <paramref name="again"/>: what is asked for can be used up and asked for again (a permit), so one granted says
        /// nothing about the next.
        /// </summary>
        public LobbyRequest CityRequestAt(LobbyKind kind, string target, MapPoint at, int withinM, bool again = false)
        {
            for (int i = m_Lobbies.Count - 1; i >= 0; i--)
            {
                LobbyRequest r = m_Lobbies[i];
                if (!r.FromState && r.Stage != LobbyStage.Withdrawn && r.Kind == kind && r.Target == target && Within(r, at, withinM)) return again && r.Stage == LobbyStage.Granted ? null : r;
            }

            return null;
        }

        /// <summary>
        /// The request (the city's or the state's own project) nearest to a spot and within <paramref name="withinM"/>
        /// of it that is still of interest: waiting, announced, or decided in the past <see cref="LobbyShownDays"/>
        /// days; never one withdrawn. The newer of two as near. Null for none.
        /// </summary>
        public LobbyRequest RequestNear(MapPoint at, int withinM)
        {
            LobbyRequest best = null;
            long bestSq = long.MaxValue;
            foreach (LobbyRequest r in m_Lobbies)
            {
                if (!IsShown(r) || !Within(r, at, withinM)) continue;
                long dx = (long)at.X - r.Location.X, dz = (long)at.Z - r.Location.Z, sq = dx * dx + dz * dz;
                if (sq > bestSq) continue;
                best = r;
                bestSq = sq;
            }

            return best;
        }

        /// <summary>
        /// Whether a request is still of interest where it was asked for: waiting, announced, its works under way,
        /// or decided in the past <see cref="LobbyShownDays"/> days; never one withdrawn.
        /// </summary>
        public bool IsShown(LobbyRequest r) =>
            r != null && (r.Stage == LobbyStage.Waiting || r.Stage == LobbyStage.Announced || r.WorksUnderWay
                || (r.Stage != LobbyStage.Withdrawn && Day - r.DecidedDay <= LobbyShownDays));

        /// <summary>The requests with a place that the map marks (issue #829): those <see cref="IsShown"/>, oldest first.</summary>
        public IEnumerable<LobbyRequest> MarkedRequests() => m_Lobbies.Where(r => r.HasLocation && IsShown(r));

        /// <summary>The shares of the cost a tool offers the city to pay, in basis points, in the order a click goes through them (issue #829).</summary>
        public static readonly IReadOnlyList<int> OfferedSharesBp = new[] { 0, 1_000, 2_500, 5_000 };

        /// <summary>The offered share after <paramref name="bp"/>, round to none after the last; none for a share not in the list.</summary>
        public static int NextOfferedShareBp(int bp)
        {
            for (int k = 0; k < OfferedSharesBp.Count; k++)
            {
                if (OfferedSharesBp[k] == bp) return OfferedSharesBp[(k + 1) % OfferedSharesBp.Count];
            }

            return OfferedSharesBp[0];
        }

        static bool Within(LobbyRequest r, MapPoint at, int withinM)
        {
            if (!r.HasLocation) return false;
            long dx = (long)at.X - r.Location.X, dz = (long)at.Z - r.Location.Z;
            return dx * dx + dz * dz <= (long)withinM * withinM;
        }

        /// <summary>
        /// How a request stands (issue #829): asked, accepted (granted, the works not started), building (the works
        /// under way), built, refused, withdrawn; a state project planned or objected to.
        /// </summary>
        public static LobbyProgress Progress(LobbyRequest r)
        {
            switch (r.Stage)
            {
                case LobbyStage.Waiting: return LobbyProgress.Asked;
                case LobbyStage.Granted:
                    if (r.Kind == LobbyKind.Funding) return LobbyProgress.Built;
                    if (r.WorksUnderWay) return LobbyProgress.Building;
                    return r.SpentCents > 0 ? LobbyProgress.Built : LobbyProgress.Accepted;
                case LobbyStage.Refused: return LobbyProgress.Refused;
                case LobbyStage.Announced: return r.Objected ? LobbyProgress.Objected : LobbyProgress.Planned;
                default: return LobbyProgress.Withdrawn;
            }
        }

        /// <summary>How a request stands, in English (translate with <see cref="Translations.T(string, object[])"/>): see <see cref="Progress"/>.</summary>
        public static string LobbyStatus(LobbyRequest r)
        {
            switch (Progress(r))
            {
                case LobbyProgress.Asked:
                    return GovernanceActors.IsHuman(r.AnsweredBy)
                        // TRANSLATORS: A text in the politics world: a request waits for a player who answers for the state (god mode). Short text: keep the translation short too
                        ? Translations.Mark("Asked: a minister answers for the state.")
                        : Translations.Mark("Asked: the state decides at a quarterly review.");
                case LobbyProgress.Accepted: return Translations.Mark("Accepted: the state starts the works (the timeline says if it could not).");
                case LobbyProgress.Building: return Translations.Mark("Building: the state's works are under way.");
                case LobbyProgress.Built:
                    return r.Kind == LobbyKind.Funding ? Translations.Mark("Accepted: the state paid its money.")
                        : r.Kind == LobbyKind.Line ? Translations.Mark("Running: the national operator runs the line and keeps its fares.")
                        : Translations.Mark("Built by the state.");
                case LobbyProgress.Refused: return Translations.Mark("Refused by the state.");
                case LobbyProgress.Objected: return Translations.Mark("The city objected: the state decides when its notice runs out.");
                case LobbyProgress.Planned: return Translations.Mark("Planned by the state: the city may object before its notice runs out.");
                // TRANSLATORS: A name or label in the politics world. Short text: keep the translation short too
                default: return Translations.Mark("Withdrawn.");
            }
        }

        /// <summary>
        /// The state project a timeline notice announced and that can still be objected to: announced, and its
        /// announcement reading <paramref name="noticeTitle"/> as the notice does. Null for any other notice.
        /// </summary>
        public LobbyRequest AnnouncedByNotice(string noticeTitle)
        {
            if (string.IsNullOrEmpty(noticeTitle)) return null;
            for (int i = m_Lobbies.Count - 1; i >= 0; i--)
            {
                LobbyRequest r = m_Lobbies[i];
                if (r.Stage == LobbyStage.Announced && StateProjectHeadline(r.Title).ToString() == noticeTitle) return r;
            }

            return null;
        }

        // TRANSLATORS: A text in the politics world. {0} is a value
        static LocalText StateProjectHeadline(LocalText title) => new LocalText("The state plans {0} here", title);

        // ---------- the state's own projects (issue #579) ----------

        /// <summary>Days between a state project's announcement and its decision: the city's time to object.</summary>
        public const int StateProjectNoticeDays = 90;

        /// <summary>
        /// The state announces a project of its own in the municipality (a
        /// service it runs; its payload builds it): after
        /// <see cref="StateProjectNoticeDays"/> it goes ahead, paid by the
        /// state, unless the city objected and the state drops it. Null when
        /// one of that kind and target is already announced, or the state's
        /// money this year cannot pay it.
        /// </summary>
        public LobbyRequest AnnounceStateProject(LobbySpec spec)
        {
            if (spec == null || spec.CostCents <= 0 || spec.CostCents > National.Budget.LeftCents
                || m_Lobbies.Any(r => r.Stage == LobbyStage.Announced && r.Kind == spec.Kind && r.Target == spec.Target))
            {
                return null;
            }

            var r = new LobbyRequest
            {
                Id = m_NextLobbyId++,
                Kind = spec.Kind,
                Title = spec.Title.IsEmpty ? new LocalText("A state project") : spec.Title,
                Target = spec.Target,
                CostCents = spec.CostCents,
                CityShareBp = 0,
                Stance = spec.Stance ?? LobbyStance(spec.Kind, spec.Target),
                HasLocation = spec.HasLocation,
                Location = spec.Location,
                Stage = LobbyStage.Announced,
                SubmittedDay = Day,
                Payload = spec.Payload,
                FromState = true,
            };
            m_Lobbies.Add(r);
            // TRANSLATORS: A heading in the politics world. {0} is a value
            Publish(NewsKind.National, "The state plans {0} here", -1, 0, 2, location: r.HasLocation ? r.Location : (MapPoint?)null,
                radius: r.HasLocation ? 2_000 : 0, args: r.Title);
            return r;
        }

        /// <summary>The mayor objects to an announced state project (the mayor's office, as for lobbying). False when there is none such, or it is decided.</summary>
        public bool ObjectToStateProject(int id, out string refusal)
        {
            refusal = null;
            LobbyRequest r = m_Lobbies.FirstOrDefault(x => x.Id == id);
            if (r == null || r.Stage != LobbyStage.Announced)
            {
                refusal = Translations.Mark("The state has no such project waiting.");
                return false;
            }

            if (!PlayerIsMayor)
            {
                refusal = Translations.Mark("Only the mayor's office lobbies the state.");
                return false;
            }

            if (r.Objected)
            {
                refusal = Translations.Mark("The city has already objected.");
                return false;
            }

            r.Objected = true;
            // TRANSLATORS: A heading in the politics world. {0} is a value
            Publish(NewsKind.National, "The city objects to {0}", MayorPartyId, 300, 1, args: r.Title);
            return true;
        }

        /// <summary>
        /// How the state weighs an objection: its own line on the project
        /// (agreement with its stance), less the objection's weight, which the
        /// city's meetings about it and its approval add to; a draw of its own
        /// leans either way. Below 0 it drops the project.
        /// </summary>
        public int StateProjectScore(LobbyRequest r)
        {
            int score = National.Ideology.Agreement(r.Stance) + 30;
            if (r.Objected) score -= 60 + Math.Min(3, r.Meetings) * 15 + (ApprovalBp - 5_000) / 250;
            return score + PoliticsRandom.Range(PoliticsRandom.Hash(m_Seed, 0x5354_5052L, r.Id), -15, 16);
        }

        void DecideStateProjects()
        {
            foreach (LobbyRequest r in m_Lobbies.Where(x => x.Stage == LobbyStage.Announced && Day - x.SubmittedDay >= StateProjectNoticeDays).ToList())
            {
                r.LastScore = StateProjectScore(r);
                if (r.Objected && r.LastScore < 0)
                {
                    r.Stage = LobbyStage.Withdrawn;
                    r.DecidedDay = Day;
                    r.Payload = null;
                    Party mayor = MayorParty;
                    if (mayor != null) mayor.TrustBp = Math.Min(10_000, mayor.TrustBp + 150);   // the town stood up to the state and won
                    // TRANSLATORS: A heading in the politics world. {0} is a value
                    Publish(NewsKind.National, "The state drops {0} after the city's objection", MayorPartyId, 1_000, 2, args: r.Title);
                }
                else
                {
                    Grant(r);
                }
            }
        }

        /// <summary>
        /// What the state really spent on a request it granted once the works
        /// are laid (issue #579): its share of the difference from the
        /// estimate comes off (or back onto) this year's money. Returns the
        /// city's share of the difference, which the caller pays (or gets back).
        /// Works that take <paramref name="worksDays"/> (issue #829) are under
        /// way until then; with none, they are built at once.
        /// </summary>
        public long SettleStateCost(int requestId, long spentCents, int worksDays = 0)
        {
            LobbyRequest r = m_Lobbies.FirstOrDefault(x => x.Id == requestId);
            if (r == null || r.Stage != LobbyStage.Granted || r.SpentCents != 0 || spentCents <= 0 || r.Kind == LobbyKind.Funding)
            {
                return 0;
            }

            r.SpentCents = spentCents;
            if (worksDays > 0)
            {
                r.WorksUnderWay = true;
                r.WorksEndDay = Day + worksDays;
            }

            long difference = spentCents - r.CostCents;
            long city = difference * r.CityShareBp / 10_000;
            long state = difference - city;
            Charge(r, state);
            return city;
        }

        /// <summary>
        /// The state could not build what it granted, its place being taken (#1868): the request counts as refused, and
        /// the state's share goes back to the money that paid it. Returns the city's share, which the caller gives back.
        /// Once only, and never for works that were settled (<see cref="SettleStateCost"/>).
        /// </summary>
        public long CancelStateWork(int requestId)
        {
            LobbyRequest r = Lobby(requestId);
            if (r == null || r.Stage != LobbyStage.Granted || r.SpentCents != 0 || r.Kind == LobbyKind.Funding)
            {
                return 0;
            }

            r.Stage = LobbyStage.Refused;
            r.DecidedDay = Day;
            Charge(r, -r.StateShareCents);
            return r.CityShareCents;
        }

        /// <summary>The state builds what it granted elsewhere than it had planned (#1868): the map's mark goes along.</summary>
        public void MoveStateWork(int requestId, MapPoint to)
        {
            LobbyRequest r = Lobby(requestId);
            if (r != null && r.HasLocation) r.Location = to;
        }

        /// <summary>
        /// The state's quarterly review: requests that have waited long enough,
        /// best rated first, are granted while this year's money lasts (and the
        /// city can pay its share); poorly rated ones are turned down, and those
        /// the money never reached are shelved after <see cref="LobbyShelfDays"/>.
        /// </summary>
        void ReviewLobbies()
        {
            List<LobbyRequest> due = m_Lobbies.Where(r => r.IsWaiting && Day - r.SubmittedDay >= LobbyReviewDays).ToList();
            foreach (LobbyRequest r in due)
            {
                r.LastScore = LobbyScore(r);
            }

            long cityMoney = m_Services.City?.MoneyCents ?? 0;
            foreach (LobbyRequest r in due.OrderByDescending(r => r.LastScore).ThenBy(r => r.Id))
            {
                if (AnswererOf(r) != GovernanceActors.Ai)
                {
                    // A person answers it (issue #1413): the review only shelves what they leave too long.
                    if (Day - r.SubmittedDay >= LobbyShelfDays)
                    {
                        // TRANSLATORS: A text in the politics world. {0} is a value
                        TurnDown(r, "Shelved by the state, with no money for it: {0}");
                    }
                }
                else if (r.LastScore < -25)
                {
                    // TRANSLATORS: A text in the politics world. {0} is a value
                    TurnDown(r, "Turned down by the state: {0}");
                }
                else if (r.LastScore >= 0 && r.StateShareCents <= MoneyLeftFor(r) && r.CityShareCents <= Math.Max(0, cityMoney))
                {
                    cityMoney -= r.CityShareCents;
                    Grant(r);
                }
                else if (Day - r.SubmittedDay >= LobbyShelfDays)
                {
                    // TRANSLATORS: A text in the politics world. {0} is a value
                    TurnDown(r, "Shelved by the state, with no money for it: {0}");
                }
            }
        }

        /// <summary>Grants a request; <paramref name="quiet"/> when the town's own head granted it as the state, which brings the mayor no credit.</summary>
        void Grant(LobbyRequest r, bool quiet = false)
        {
            r.Stage = LobbyStage.Granted;
            r.DecidedDay = Day;
            r.AnsweredBy = GovernanceActors.Ai;
            Charge(r, r.StateShareCents);
            if (!quiet && !r.FromState)
            {
                // Bringing the state's money home is the mayor's success.
                Party mayor = MayorParty;
                if (mayor != null) mayor.TrustBp = Math.Min(10_000, mayor.TrustBp + 200);
                // TRANSLATORS: A news heading. {0} is what the mayor asked the state for, as the title of its card, such as "A roundabout"
                Publish(NewsKind.National, "Granted by the state: {0}", MayorPartyId, 1_500, 2, location: r.HasLocation ? r.Location : (MapPoint?)null,
                    radius: r.HasLocation ? 2_000 : 0, args: r.Title);
            }

            LobbyGranted?.Invoke(r);
            r.Payload = null;
        }

        /// <summary>The target of a request for a permit to fell wood (issue #1823).</summary>
        public const string FellingPermitTarget = "felling-permit";

        /// <summary>
        /// The texts of the news before #2116, which saved games still hold with their values: marked so they stay in the
        /// translation template and an old save's news does not turn English.
        /// </summary>
        internal static readonly string[] SavedNewsTexts =
        {
            // TRANSLATORS: An older news heading, still shown in saved games. {0} is what the mayor asked for
            Translations.Mark("The mayor asks the state for {0}"),
            // TRANSLATORS: An older news heading, still shown in saved games. {0} is what the mayor asked for
            Translations.Mark("The state grants {0}"),
            // TRANSLATORS: An older news heading, still shown in saved games. {0} is what the mayor asked for
            Translations.Mark("The state turns down {0}"),
            // TRANSLATORS: An older news heading, still shown in saved games. {0} is what the mayor asked for
            Translations.Mark("The state shelves {0}: no money for it"),
            // TRANSLATORS: Inside an older news heading such as "The state grants {0}", still shown in saved games
            Translations.Mark("a permit to fell wood for the city's works"),
        };

        void TurnDown(LobbyRequest r, [Localised] string headline)
        {
            r.Stage = LobbyStage.Refused;
            r.DecidedDay = Day;
            r.Payload = null;
            r.AnsweredBy = GovernanceActors.Ai;
            Publish(NewsKind.National, headline, MayorPartyId, -500, 1, args: r.Title);
        }

        // ---------- saving (politics version 4) ----------

        void WriteLobbying(BinaryWriter o)
        {
            StateBudget b = National.Budget;
            o.Write(b.Year);
            o.Write(b.YearCents);
            o.Write(b.GrantedCents);
            o.Write(b.GrantedTotalCents);
            o.Write(m_NextLobbyId);
            o.Write(m_Lobbies.Count);
            foreach (LobbyRequest r in m_Lobbies)
            {
                o.Write(r.Id);
                o.Write((byte)r.Kind);
                WriteText(o, r.Title);
                WriteString(o, r.Target);
                o.Write(r.CostCents);
                o.Write(r.CityShareBp);
                WriteIdeology(o, r.Stance);
                o.Write(r.HasLocation);
                o.Write(r.Location.X);
                o.Write(r.Location.Z);
                o.Write((byte)r.Stage);
                o.Write(r.SubmittedDay);
                o.Write(r.DecidedDay);
                o.Write(r.Meetings);
                o.Write(r.LastMeetingDay);
                o.Write(r.LastScore);
                bool payload = (r.IsWaiting || r.Stage == LobbyStage.Announced) && r.Payload is IProposalPayload;
                o.Write(payload);
                if (payload)
                {
                    ProposalPayloads.Write(o, (IProposalPayload)r.Payload);
                }
            }
        }

        void ReadLobbying(BinaryReader i)
        {
            StateBudget b = National.Budget;
            b.Year = i.ReadInt32();
            b.YearCents = i.ReadInt64();
            b.GrantedCents = i.ReadInt64();
            b.GrantedTotalCents = i.ReadInt64();
            m_NextLobbyId = Math.Max(1, i.ReadInt32()); // a save upgraded from version 4 has zeros here
            int count = i.ReadInt32();
            for (int k = 0; k < count; k++)
            {
                var r = new LobbyRequest
                {
                    Id = i.ReadInt32(),
                    Kind = (LobbyKind)i.ReadByte(),
                    Title = ReadText(i),
                    Target = ReadString(i),
                    CostCents = i.ReadInt64(),
                    CityShareBp = i.ReadInt32(),
                    Stance = ReadIdeology(i),
                    HasLocation = i.ReadBoolean(),
                };
                int x = i.ReadInt32();
                int z = i.ReadInt32();
                r.Location = new MapPoint(x, z);
                r.Stage = (LobbyStage)i.ReadByte();
                r.SubmittedDay = i.ReadInt64();
                r.DecidedDay = i.ReadInt64();
                r.Meetings = i.ReadInt32();
                r.LastMeetingDay = i.ReadInt64();
                r.LastScore = i.ReadInt32();
                if (i.ReadBoolean())
                {
                    r.Payload = ProposalPayloads.Read(i, out string warning);
                    if (warning != null)
                    {
                        m_LoadWarnings.Add(warning);
                    }
                }

                m_Lobbies.Add(r);
            }
        }

        // ---------- saving (politics version 15) ----------

        /// <summary>The waiting requests a person answers for the state (issue #1413): each one's id and who.</summary>
        void WriteLobbyAnswerers(BinaryWriter o)
        {
            List<LobbyRequest> asked = m_Lobbies.Where(r => r.IsWaiting && GovernanceActors.IsHuman(r.AnsweredBy)).ToList();
            o.Write(asked.Count);
            foreach (LobbyRequest r in asked)
            {
                o.Write(r.Id);
                o.Write(r.AnsweredBy);
            }
        }

        void ReadLobbyAnswerers(BinaryReader i)
        {
            int count = i.ReadInt32();
            if (count < 0 || count > m_Lobbies.Count)
            {
                throw new InvalidDataException($"politics save has people answering {count} of {m_Lobbies.Count} lobbying requests");
            }

            for (int k = 0; k < count; k++)
            {
                int id = i.ReadInt32();
                int player = i.ReadInt32();
                LobbyRequest r = Lobby(id);
                if (r == null || !GovernanceActors.IsHuman(player))
                {
                    throw new InvalidDataException($"politics save has player {player} answering request {id}, which it does not have");
                }

                r.AnsweredBy = player;
            }
        }
    }
}
