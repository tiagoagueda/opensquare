using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// When the region's head is elected (issue #1409), from the ruleset's
    /// <c>elections.region</c>: every <see cref="TermYears"/> years on
    /// <see cref="Month"/>/<see cref="Day"/>, in the years of
    /// <see cref="CycleYear"/>'s cycle when it is set (else the first one term
    /// after the game starts). The region's voters are those of its member
    /// towns, counted by residents, or one voice a town (<see cref="ByTowns"/>:
    /// a college of the towns' councillors, as Portugal's CCDR).
    /// </summary>
    public sealed class RegionElectionRules
    {
        public int TermYears { get; set; } = 5;
        public int CycleYear { get; set; }
        public int Month { get; set; } = 3;
        public int Day { get; set; } = 1;
        public bool ByTowns { get; set; }

        /// <summary>The day number of the election in <paramref name="year"/>.</summary>
        public long DayIn(int year) => GameCalendar.DaysFromCivil(year, Math.Max(1, Math.Min(12, Month)), Math.Max(1, Math.Min(28, Day)));

        /// <summary>The first election after day <paramref name="today"/> in a region that starts then.</summary>
        public long First(long today)
        {
            GameCalendar.CivilFromDays(today, out int year, out _, out _);
            int term = Math.Max(1, TermYears);
            if (CycleYear == 0)
            {
                return DayIn(year + term);
            }

            int offset = ((year - CycleYear) % term + term) % term;
            int y = offset == 0 ? year : year + term - offset;
            long day = DayIn(y);
            return day > today ? day : DayIn(y + term);
        }

        /// <summary>The election after the one held on day <paramref name="held"/>.</summary>
        public long After(long held)
        {
            GameCalendar.CivilFromDays(held, out int year, out _, out _);
            return DayIn(year + Math.Max(1, TermYears));
        }
    }

    /// <summary>What the region did for a town, for its standing there (issue #1409).</summary>
    public enum RegionDeed : byte
    {
        /// <summary>Its president granted the town's request for co-funding.</summary>
        Granted,

        /// <summary>Its president refused it.</summary>
        Refused,

        /// <summary>Its president let the request wait until the formula answered.</summary>
        LeftToFormula,

        /// <summary>Its president offered co-funding of their own accord.</summary>
        Offered,
    }

    /// <summary>
    /// The region and one member town (issue #1409): its standing among the
    /// town's voters, and the standing grant the region pays it each month (the
    /// region's agreement with that town).
    /// </summary>
    public sealed class RegionTown
    {
        /// <summary>The town's number on the territory layer (1: the main municipality).</summary>
        public byte Number { get; internal set; }

        /// <summary>The region's standing among the town's voters, 0 to 10 000 bp; 5 000 is even.</summary>
        public int StandingBp { get; internal set; } = RegionGovernment.EvenBp;

        /// <summary>What the region pays the town a month (0: no grant).</summary>
        public long GrantMonthlyCents { get; internal set; }

        /// <summary>The month (since 1970) after which the grant ends.</summary>
        public long GrantUntilMonth { get; internal set; }

        /// <summary>Everything the region's grants paid the town so far.</summary>
        public long GrantedCents { get; internal set; }
    }

    /// <summary>A regional election (issue #1409): on what day, the head's standing across the region, whether they kept (or won) the office.</summary>
    public sealed class RegionVote
    {
        public long Day { get; internal set; }

        /// <summary>The person the election was about (<see cref="RegionGovernment.ElectionPlayer"/>), or the AI.</summary>
        public int Player { get; internal set; }

        public int ShareBp { get; internal set; }
        public bool Won { get; internal set; }
    }

    /// <summary>
    /// One government for the region above the game's towns (issue #1409): the
    /// region's offices (its head, the generic <c>regional_president</c>,
    /// Portugal's <c>presidente_ccdr</c>, France's <c>president_region</c>, and
    /// any office of the same level), its own budget, and its agreements with
    /// each member town (a standing grant), apart from the towns' governments.
    /// The member towns are the main municipality and every neighbour with a
    /// government of its own (<see cref="GovernanceSession.RegionMembers"/>).
    /// A player seated above the town (<see cref="GovernanceSession.AboveTown"/>)
    /// is checked against it, for the region's own permissions only
    /// (<see cref="IsRegionPermission"/>); the region's opinions, funding and
    /// networks act in every member town. Its head is elected by the region's
    /// voters as the ruleset's <c>elections.region</c> says
    /// (<see cref="StepDay"/>, through <see cref="GovernanceState.SyncElection(int, bool, string, string)"/>).
    /// Pure: every machine makes the same one.
    /// </summary>
    public sealed class RegionGovernment
    {
        /// <summary>Layout of the region block of the <c>governance</c> section; 2 adds the budget's fiscal standing (issue #1796).</summary>
        public const byte Layout = 2;

        /// <summary>Even standing: half the voters for the region's head, half against.</summary>
        public const int EvenBp = 5_000;

        /// <summary>How a deed moves the region's standing in a town, in bp.</summary>
        public const int GrantedBp = 400, RefusedBp = -400, LeftToFormulaBp = -250, OfferedBp = 150;

        /// <summary>A month of a standing grant to a town, in bp; a month with the region overdrawn, in every town.</summary>
        public const int GrantMonthBp = 60, OverdrawnMonthBp = -100;

        /// <summary>Each month the standing comes back towards even by this share of the gap (the voters forget).</summary>
        public const int ForgetDivisor = 24;

        /// <summary>Longest standing grant, in months; largest a month, in cents (10 million euros).</summary>
        public const int MaxGrantMonths = 120;
        public const long MaxGrantMonthlyCents = 1_000_000_000L;

        /// <summary>The budget line the towns receive the region's grants on.</summary>
        public const string GrantLine = "transfer:region";

        readonly SortedDictionary<byte, RegionTown> m_Towns = new SortedDictionary<byte, RegionTown>();
        readonly HashSet<string> m_Offices;
        byte[] m_PendingBudget;
        bool m_PendingStanding; // whether the standing follows the budget in it (layout 2)

        RegionGovernment(GovernanceDefinition definition, OfficeDefinition head, GovernanceState state)
        {
            HeadOffice = head.Id;
            LevelId = head.Level;
            State = state;
            m_Offices = new HashSet<string>(definition.Offices.Where(o => o.Level == head.Level && o.Organisation == null).Select(o => o.Id), StringComparer.Ordinal);
            Offices = definition.Offices.Where(o => m_Offices.Contains(o.Id)).Select(o => o.Id).ToList();
        }

        /// <summary>The region's offices and who holds them (a government under the game's hierarchy; only the region's offices count in it).</summary>
        public GovernanceState State { get; }

        public GovernanceDefinition Definition => State.Definition;

        /// <summary>The region's head office.</summary>
        public string HeadOffice { get; }

        /// <summary>The region's level (<see cref="GovernmentTier.Id"/>).</summary>
        public string LevelId { get; }

        /// <summary>The offices of the region's level, in script order.</summary>
        public IReadOnlyList<string> Offices { get; }

        /// <summary>The person the region's elections are about (its head seated in the lobby), or <see cref="GovernanceActors.Ai"/>.</summary>
        public int ElectionPlayer { get; internal set; } = GovernanceActors.Ai;

        /// <summary>The ruleset's regional elections, or null (none: a seat lasts the game). Set by the government system each tick.</summary>
        public RegionElectionRules Elections { get; set; }

        /// <summary>The day of the next regional election, 0 before it is set.</summary>
        public long NextElectionDay { get; private set; }

        /// <summary>The last regional election, or null.</summary>
        public RegionVote LastVote { get; private set; }

        /// <summary>The region's own budget, or null until the economy runs (<see cref="EnsureBudget"/>).</summary>
        public MunicipalBudget Budget { get; private set; }

        /// <summary>The towns the region has dealt with, by number.</summary>
        public IEnumerable<RegionTown> Towns => m_Towns.Values;

        /// <summary>The office that heads the region in <paramref name="d"/>: playable, the head of a level above the player's (not the state), granting one of the <c>region.*</c> permissions; or null (no region to play).</summary>
        public static OfficeDefinition HeadOf(GovernanceDefinition d)
        {
            if (d == null)
            {
                return null;
            }

            List<GovernmentTier> path = d.PathTo(d.PlayerLevel).ToList();
            return d.Offices
                .Where(o => o.Head && o.Organisation == null && o.Playable == Playability.Yes && o.Filling != OfficeFilling.ExOfficio && !o.Territorial &&
                            o.Level != d.PlayerLevel && path.Any(t => t.Id == o.Level && t.Kind != LevelKind.State) &&
                            o.Grants.Any(g => g != "*" && g.StartsWith("region.", StringComparison.Ordinal)))
                .OrderBy(o => path.FindIndex(t => t.Id == o.Level))
                .FirstOrDefault();
        }

        /// <summary>A new region government for <paramref name="d"/>, run by the game; null when the hierarchy has no region to play (<see cref="HeadOf"/>).</summary>
        public static RegionGovernment Create(GovernanceDefinition d)
        {
            OfficeDefinition head = HeadOf(d);
            if (head == null)
            {
                return null;
            }

            var state = new GovernanceState(d, VacancyPolicy.Ai);
            state.SetElected(head.Id, GovernanceActors.Ai);
            return new RegionGovernment(d, head, state);
        }

        /// <summary>True for an office of the region's level.</summary>
        public bool IsRegionOffice(string officeId) => officeId != null && m_Offices.Contains(officeId);

        /// <summary>The permissions a region office acts on in the member towns: <c>region.*</c>, and the woodland oversight the region keeps (issue #1408).</summary>
        public static bool IsRegionPermission(string permission) =>
            permission != null && (permission.StartsWith("region.", StringComparison.Ordinal) || permission == Permissions.StateOversight);

        /// <summary>
        /// Whether <paramref name="actor"/> may act on <paramref name="permission"/> as the region:
        /// through a region office, for a region permission (or, as the game's host, a <c>game.*</c> one).
        /// </summary>
        public bool Allows(int actor, string permission)
        {
            if (string.IsNullOrEmpty(permission) || actor == GovernanceActors.Rules)
            {
                return true;
            }

            if (permission.StartsWith("game.", StringComparison.Ordinal))
            {
                return State.Allows(actor, permission);
            }

            return IsRegionPermission(permission) && State.Allows(actor, permission);
        }

        /// <summary>
        /// Seats <paramref name="player"/> in region office <paramref name="officeId"/> (out of
        /// any other region office); the head's holder becomes the person its elections are about.
        /// False for an office not of the region's level, held ex officio, or not theirs to play.
        /// </summary>
        public bool Take(int player, string officeId)
        {
            OfficeDefinition o = Definition.Office(officeId);
            if (!GovernanceActors.IsHuman(player) || o == null || !IsRegionOffice(officeId) || o.Filling == OfficeFilling.ExOfficio || !State.IsPlayableBy(officeId, player))
            {
                return false;
            }

            State.TakeOffice(player, officeId);
            if (officeId == HeadOffice)
            {
                ElectionPlayer = player;
            }

            return true;
        }

        /// <summary><paramref name="player"/> leaves every region office; an emptied head office goes to the game.</summary>
        public void Leave(int player)
        {
            foreach (string office in Offices)
            {
                State.Unseat(office, player);
            }

            if (State.IsVacant(HeadOffice))
            {
                State.SetElected(HeadOffice, GovernanceActors.Ai);
            }

            if (ElectionPlayer == player)
            {
                ElectionPlayer = GovernanceActors.Ai;
            }
        }

        /// <summary>The region's dealings with town <paramref name="number"/> (made when first asked).</summary>
        public RegionTown Town(byte number)
        {
            if (!m_Towns.TryGetValue(number, out RegionTown t))
            {
                t = new RegionTown { Number = number };
                m_Towns[number] = t;
            }

            return t;
        }

        /// <summary>The region's dealings with town <paramref name="number"/>, or null. Never makes one.</summary>
        public RegionTown Find(byte number) => m_Towns.TryGetValue(number, out RegionTown t) ? t : null;

        /// <summary>What the region did moves its standing in town <paramref name="number"/>.</summary>
        public void Note(byte number, RegionDeed deed)
        {
            int by;
            switch (deed)
            {
                case RegionDeed.Granted: by = GrantedBp; break;
                case RegionDeed.Refused: by = RefusedBp; break;
                case RegionDeed.LeftToFormula: by = LeftToFormulaBp; break;
                default: by = OfferedBp; break;
            }

            Move(Town(number), by);
        }

        static void Move(RegionTown t, int by) => t.StandingBp = Math.Max(0, Math.Min(10_000, t.StandingBp + by));

        /// <summary>
        /// The region's agreement with town <paramref name="number"/>: a grant of
        /// <paramref name="monthlyCents"/> a month for <paramref name="months"/> months from
        /// <paramref name="month"/> (months since 1970), paid from the region's budget while
        /// its funds last; 0 ends it. Returns null, or English saying why not.
        /// </summary>
        public string SetGrant(byte number, long monthlyCents, int months, long month)
        {
            if (monthlyCents < 0 || monthlyCents > MaxGrantMonthlyCents)
            {
                // TRANSLATORS: Why the regional president's grant to a town could not be set (issue #1409)
                return Translations.Mark("A grant is between nothing and ten million a month.");
            }

            if (monthlyCents > 0 && (months < 1 || months > MaxGrantMonths))
            {
                // TRANSLATORS: Why the regional president's grant to a town could not be set (issue #1409)
                return Translations.Mark("A grant runs for one month to ten years.");
            }

            RegionTown t = Town(number);
            t.GrantMonthlyCents = monthlyCents;
            t.GrantUntilMonth = monthlyCents > 0 ? month + months - 1 : 0;
            return null;
        }

        /// <summary>The head's standing across the members, weighted by their residents (or one voice a town), in bp.</summary>
        public int ShareBp(IEnumerable<byte> members, Func<byte, int> residents)
        {
            long sum = 0, weight = 0;
            foreach (byte m in members ?? Enumerable.Empty<byte>())
            {
                long w = Elections != null && Elections.ByTowns ? 1 : Math.Max(1, residents?.Invoke(m) ?? 1);
                sum += (Find(m)?.StandingBp ?? EvenBp) * w;
                weight += w;
            }

            return weight == 0 ? EvenBp : (int)(sum / weight);
        }

        /// <summary>
        /// A day of the region: on its election day the region's voters (the
        /// <paramref name="members"/>' residents) re-elect its head or not: the person
        /// its elections are about keeps (or wins back) the head office when their standing
        /// is even or better, else the game takes it (<see cref="GovernanceState.SyncElection(int, bool, string, string)"/>).
        /// Returns the election held today, or null.
        /// </summary>
        public RegionVote StepDay(long day, IEnumerable<byte> members, Func<byte, int> residents)
        {
            if (Elections == null)
            {
                return null;
            }

            if (NextElectionDay == 0)
            {
                NextElectionDay = Elections.First(day);
                return null;
            }

            if (day < NextElectionDay)
            {
                return null;
            }

            int share = ShareBp(members, residents);
            var vote = new RegionVote { Day = NextElectionDay, Player = ElectionPlayer, ShareBp = share, Won = share >= EvenBp };
            if (GovernanceActors.IsHuman(ElectionPlayer))
            {
                State.SyncElection(ElectionPlayer, vote.Won, HeadOffice, null);
            }

            LastVote = vote;
            NextElectionDay = Elections.After(NextElectionDay);
            return vote;
        }

        /// <summary>Makes the region's budget once the economy runs: the economy's debt rules, the state's transfer by residents its only income, and a year of it to start with (or the saved one).</summary>
        public void EnsureBudget(IFiscalRules economy, long calendarMs, int residents)
        {
            if (Budget != null || economy == null)
            {
                return;
            }

            var rules = new RegionFiscalRules(economy, Math.Max(0, (long)residents) * Agreements.RegionalCentsPerResident);
            var budget = new MunicipalBudget(rules, calendarMs);
            if (m_PendingBudget != null)
            {
                byte[] pending = m_PendingBudget;
                m_PendingBudget = null;
                try
                {
                    using (var reader = new Saving.BoundedBinaryReader(new MemoryStream(pending)))
                    {
                        budget.Read(reader);
                        if (m_PendingStanding) budget.ReadStanding(reader);
                    }
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    budget = new MunicipalBudget(rules, calendarMs);   // damaged bytes: a new budget, once
                }
            }

            Budget = budget;
        }

        /// <summary>
        /// Closes the region's month: the standing grants to the towns paid from its
        /// budget while its funds last (each town receives it on <see cref="GrantLine"/>
        /// in <paramref name="budgetOf"/>), the standings move (a grant paid, the region
        /// overdrawn, and back towards even), then the budget's own month: the state's
        /// transfer by the members' residents, loans and overdraft. <paramref name="month"/>:
        /// months since 1970 of the month closed. Returns what each town received.
        /// </summary>
        public List<(byte town, long cents)> CloseMonth(long calendarMs, long month, IReadOnlyList<byte> members, Func<byte, int> residents, Func<byte, MunicipalBudget> budgetOf)
        {
            var paid = new List<(byte, long)>();
            var isMember = new HashSet<byte>(members ?? Array.Empty<byte>());
            foreach (RegionTown t in m_Towns.Values)
            {
                if (t.GrantMonthlyCents <= 0)
                {
                    continue;
                }

                MunicipalBudget town = isMember.Contains(t.Number) ? budgetOf?.Invoke(t.Number) : null;
                long cents = Budget == null ? 0 : Math.Min(t.GrantMonthlyCents, Math.Max(0, Budget.BalanceCents));
                if (town != null && cents > 0)
                {
                    Budget.Pay("grant:town_" + t.Number, cents);
                    town.Receive(GrantLine, cents);
                    t.GrantedCents += cents;
                    Move(t, GrantMonthBp);
                    paid.Add((t.Number, cents));
                }

                if (month >= t.GrantUntilMonth)
                {
                    t.GrantMonthlyCents = 0;
                    t.GrantUntilMonth = 0;
                }
            }

            bool overdrawn = Budget != null && Budget.Overdrawn;
            foreach (byte m in isMember)
            {
                Town(m);
            }

            foreach (RegionTown t in m_Towns.Values)
            {
                if (overdrawn) Move(t, OverdrawnMonthBp);
                t.StandingBp += (EvenBp - t.StandingBp) / ForgetDivisor;
            }

            if (Budget != null)
            {
                long people = 0;
                foreach (byte m in isMember) people += Math.Max(0, residents?.Invoke(m) ?? 0);
                Budget.CloseMonth(calendarMs, (int)Math.Min(int.MaxValue, people), _ => false);
            }

            return paid;
        }

        // ---- saving ------------------------------------------------------------

        /// <summary>Writes the region (its offices, elections, towns and budget).</summary>
        public void Write(BinaryWriter o)
        {
            o.Write(Layout);
            State.Write(o);
            o.Write(ElectionPlayer);
            o.Write(NextElectionDay);
            o.Write(LastVote != null);
            if (LastVote != null)
            {
                o.Write(LastVote.Day);
                o.Write(LastVote.Player);
                o.Write(LastVote.ShareBp);
                o.Write(LastVote.Won);
            }

            o.Write(m_Towns.Count);
            foreach (RegionTown t in m_Towns.Values)
            {
                o.Write(t.Number);
                o.Write(t.StandingBp);
                o.Write(t.GrantMonthlyCents);
                o.Write(t.GrantUntilMonth);
                o.Write(t.GrantedCents);
            }

            byte[] budget = m_PendingBudget;
            bool standing = m_PendingStanding;
            if (Budget != null)
            {
                using var m = new MemoryStream();
                using (var b = new BinaryWriter(m))
                {
                    Budget.Write(b);
                    Budget.WriteStanding(b);
                }

                budget = m.ToArray();
                standing = true;
            }

            o.Write(budget != null);
            if (budget != null)
            {
                o.Write(budget.Length);
                o.Write(budget);
                o.Write(standing);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote, under <paramref name="d"/>; null when the hierarchy has no region any more. Bounded: bad values are refused.</summary>
        public static RegionGovernment Read(BinaryReader i, GovernanceDefinition d)
        {
            byte layout = i.ReadByte();
            if (layout < 1 || layout > Layout)
            {
                throw new InvalidDataException($"region layout {layout} is not supported");
            }

            GovernanceState state = GovernanceState.Read(i, d);
            int electionPlayer = i.ReadInt32();
            if (!GovernanceActors.IsHuman(electionPlayer) && electionPlayer != GovernanceActors.Ai)
            {
                throw new InvalidDataException($"the region's elections are about actor {electionPlayer}");
            }

            long next = i.ReadInt64();
            RegionVote last = null;
            if (i.ReadBoolean())
            {
                last = new RegionVote { Day = i.ReadInt64(), Player = i.ReadInt32(), ShareBp = i.ReadInt32(), Won = i.ReadBoolean() };
                if (last.ShareBp < 0 || last.ShareBp > 10_000)
                {
                    throw new InvalidDataException("a regional election's share is out of range");
                }
            }

            int count = i.ReadInt32();
            if (count < 0 || count > 255)
            {
                throw new InvalidDataException($"the region has {count} towns");
            }

            var towns = new List<RegionTown>();
            for (int k = 0; k < count; k++)
            {
                var t = new RegionTown
                {
                    Number = i.ReadByte(),
                    StandingBp = i.ReadInt32(),
                    GrantMonthlyCents = i.ReadInt64(),
                    GrantUntilMonth = i.ReadInt64(),
                    GrantedCents = i.ReadInt64(),
                };
                if (t.StandingBp < 0 || t.StandingBp > 10_000 || t.GrantMonthlyCents < 0 || t.GrantMonthlyCents > MaxGrantMonthlyCents || t.GrantedCents < 0 ||
                    towns.Any(x => x.Number == t.Number))
                {
                    throw new InvalidDataException($"the region's dealings with town {t.Number} are out of range");
                }

                towns.Add(t);
            }

            byte[] budget = null;
            bool standing = false;
            if (i.ReadBoolean())
            {
                int length = i.ReadInt32();
                if (length < 0 || length > GovernanceSession.MaxWorldBytes)
                {
                    throw new InvalidDataException($"the region's saved budget of {length} bytes");
                }

                budget = i.ReadBytes(length);
                if (budget.Length != length)
                {
                    throw new EndOfStreamException("the region's saved budget is cut short");
                }

                standing = layout >= 2 && i.ReadBoolean();
            }

            OfficeDefinition head = HeadOf(d);
            if (head == null)
            {
                return null;   // the hierarchy has no region to play any more: it is dropped
            }

            var region = new RegionGovernment(d, head, state) { ElectionPlayer = electionPlayer, NextElectionDay = next, LastVote = last, m_PendingBudget = budget, m_PendingStanding = standing };
            foreach (RegionTown t in towns)
            {
                region.m_Towns[t.Number] = t;
            }

            if (state.IsVacant(head.Id))
            {
                state.SetElected(head.Id, GovernanceActors.Ai);
            }

            return region;
        }
    }

    /// <summary>
    /// The region's fiscal rules (issue #1409): no taxes, fees or grants of its own;
    /// the state's transfer by the residents of its member towns (the region's
    /// co-funding envelope, <see cref="Agreements.RegionalCentsPerResident"/> a year)
    /// its income; the economy's debt rules and banks.
    /// </summary>
    sealed class RegionFiscalRules : IFiscalRules
    {
        readonly IFiscalRules m_Economy;
        readonly TransferRule[] m_Transfers;

        public RegionFiscalRules(IFiscalRules economy, long startingCents)
        {
            m_Economy = economy ?? throw new ArgumentNullException(nameof(economy));
            StartingCashCents = startingCents;
            m_Transfers = new[] { new TransferRule { Id = "state_region", Name = "State transfer to the region", PerResidentPerYearCents = Agreements.RegionalCentsPerResident } };
        }

        public string Id => m_Economy.Id + ":region";
        public IReadOnlyList<TaxRate> Taxes => Array.Empty<TaxRate>();
        public IReadOnlyList<FeeRule> Fees => Array.Empty<FeeRule>();
        public IReadOnlyList<TransferRule> Transfers => m_Transfers;
        public IReadOnlyList<GrantRule> Grants => Array.Empty<GrantRule>();
        public DebtRule Debt => m_Economy.Debt;
        public long MinimumWageMonthCents => m_Economy.MinimumWageMonthCents;
        public long StartingCashCents { get; }
        public int StateIncomeTaxBp => m_Economy.StateIncomeTaxBp;
        public long DebtLimitCents(IReadOnlyList<long> yearlyRevenueCents) => m_Economy.DebtLimitCents(yearlyRevenueCents);
        public long TaxDue(string taxId, long baseCents, int rateBp) => 0;
    }
}
