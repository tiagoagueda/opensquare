using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Politics
{
    /// <summary>A department a coalition partner may ask to run by its own line (issue #1790).</summary>
    public enum PartnerDepartment : byte
    {
        None,

        /// <summary>The town's money: taxes move towards the partner's line each January, and the office keeps the loans in order (<see cref="OfficeAi"/>).</summary>
        Treasury,

        /// <summary>Public services: once a quarter the office puts up what the partner's line asks for where homes go without.</summary>
        Services,
    }

    /// <summary>The offices of the town's government as a coalition needs them (issue #1790); <c>GovernanceOffices</c> over the running government.</summary>
    public interface IPartnerOffices
    {
        /// <summary>The town's office that runs a department and that a party colleague could take or has already, or null when people hold them all.</summary>
        string OfficeFor(PartnerDepartment department);

        /// <summary>A party colleague (the game) holds the office and may run the department from it.</summary>
        bool RunByColleague(string office, PartnerDepartment department);

        /// <summary>The colleague leaves the office with the party that sent them.</summary>
        void Vacate(string office, PartnerDepartment department);
    }

    /// <summary>A party governing with the mayor: since when, what it asked for and whether it has warned (issue #1790).</summary>
    public sealed class CoalitionPartner
    {
        /// <summary>No warning given.</summary>
        public const long NotWarned = -1;

        public int PartyId { get; internal set; }
        public long SinceDay { get; internal set; }

        /// <summary>The day it warned the mayor, or <see cref="NotWarned"/>.</summary>
        public long WarnedDay { get; internal set; } = NotWarned;

        public bool Warned => WarnedDay != NotWarned;

        /// <summary>The department it asked to run, and the office that does it; none when no office was free.</summary>
        public PartnerDepartment Department { get; internal set; }

        public string Office { get; internal set; }
    }

    /// <summary>What a partner makes of the government, in points (issue #1790): it warns below <see cref="PoliticsWorld.PartnerPatience"/>.</summary>
    public struct PartnerMood
    {
        /// <summary>What it was promised: kept, on the way, or late.</summary>
        public int Terms;

        /// <summary>What the mayor's side carried in the last quarter, against its programme or for it.</summary>
        public int Votes;

        /// <summary>The mayor's approval: nobody sinks with a mayor gladly.</summary>
        public int Approval;

        /// <summary>The department it asked for: given, or still waited for.</summary>
        public int Department;

        public int Sum => Terms + Votes + Approval + Department;
    }

    public sealed partial class PoliticsWorld
    {
        /// <summary>Days a coalition term gives: a year and a half, or until the election when that is nearer.</summary>
        public const int CoalitionTermDays = 540;

        /// <summary>Days before a party that left the mayor's government, or was put out of it, talks about another.</summary>
        public const int CoalitionWaitDays = 365;

        /// <summary>Trust the mayor's party loses when a coalition ends before the election, whoever ends it.</summary>
        public const int CoalitionBreakTrustBp = 600;

        /// <summary>A partner whose mood (<see cref="MoodOf"/>) is below this warns, and leaves when it still is a quarter later.</summary>
        public const int PartnerPatience = -25;

        /// <summary>Days a partner waits for the department it asked for before it counts against the mayor.</summary>
        public const int DepartmentPatienceDays = 90;

        /// <summary>A quarter's notice: a partner warns about a term at the last review that is still so many days before its deadline.</summary>
        public const int PartnerNoticeDays = 90;

        /// <summary>The longest office id a save may hold.</summary>
        const int MaxOfficeId = 200;

        readonly SortedDictionary<int, CoalitionPartner> m_Partners = new SortedDictionary<int, CoalitionPartner>();

        /// <summary>The day each party last left the player's government before an election; one that left another mayor's bears the player no grudge.</summary>
        readonly SortedDictionary<int, long> m_LeftGovernment = new SortedDictionary<int, long>();

        /// <summary>The mayor's partners, by party id.</summary>
        public IReadOnlyCollection<CoalitionPartner> Partners => m_Partners.Values;

        /// <summary>A party's part in the government, or null when it is not one of the mayor's partners.</summary>
        public CoalitionPartner PartnerOf(int partyId) => m_Partners.TryGetValue(partyId, out CoalitionPartner p) ? p : null;

        /// <summary>The partner that really runs a department now (its party's colleague holds the office), or null.</summary>
        public CoalitionPartner RunnerOf(PartnerDepartment department)
        {
            foreach (CoalitionPartner p in m_Partners.Values)
            {
                if (p.Department == department && department != PartnerDepartment.None && RunsItsDepartment(p)) return p;
            }

            return null;
        }

        /// <summary>The partner asked for a department and a party colleague of its holds the office.</summary>
        public bool RunsItsDepartment(CoalitionPartner p) =>
            p.Department != PartnerDepartment.None && m_Services.Offices != null && m_Services.Offices.RunByColleague(p.Office, p.Department);

        /// <summary>
        /// How willing a party is to govern with the player, in points; it accepts from 0 (issue #1790). How close the
        /// two stand, whether the player's line suits what the party wants done (<see cref="Party.Goals"/>), trust in
        /// the player's party, a mayor in need of a majority, and less with each partner already in.
        /// Generated parties stand 180 to 330 apart: about half of them would, and most towns have somebody.
        /// </summary>
        public int CoalitionScore(Party party) => 220 - party.Ideology.DistanceTo(PlayerParty.Ideology) + GoalsInCommon(party)
            + (PlayerParty.TrustBp - 5_000) * Electorate.TrustPoints / 5_000 + (CoalitionHasMajority ? 0 : 30) - 25 * PartnerCount;

        /// <summary>How far the player's party agrees with what a party wants done, -60 to 60.</summary>
        int GoalsInCommon(Party party)
        {
            int sum = 0;
            foreach (PromiseSpec goal in party.Goals) sum += PlayerParty.Ideology.Agreement(goal.Stance);
            return party.Goals.Count == 0 ? 0 : PMath.Clamp(sum / party.Goals.Count, -60, 60);
        }

        int PartnerCount => m_Coalition.Count(id => id != MayorPartyId);

        /// <summary>
        /// What a party would ask for to join now: one promise for the first partner, one more for each after it, best
        /// first, and a department to run by its line (or one promise more, when no office is free for it).
        /// </summary>
        public List<PromiseSpec> CoalitionPrice(Party party, out PartnerDepartment department, out string office)
        {
            department = PartnerDepartment.None;
            office = null;
            // Low taxes or public money are the treasury's business; every other line shows in the services.
            Ideology i = party.Ideology;
            bool money = Math.Abs(i.Economy) >= Math.Max(Math.Abs(i.Environment), Math.Max(Math.Abs(i.Growth), Math.Abs(i.Social)));
            foreach (PartnerDepartment d in money ? new[] { PartnerDepartment.Treasury, PartnerDepartment.Services } : new[] { PartnerDepartment.Services, PartnerDepartment.Treasury })
            {
                if (m_Partners.Values.Any(p => p.Department == d)) continue;
                office = m_Services.Offices?.OfficeFor(d);
                if (office == null) continue;
                department = d;
                break;
            }

            int terms = 1 + PartnerCount + (department == PartnerDepartment.None ? 1 : 0);
            return party.Goals.Where(g => EmptyPromise(g) == null).Take(terms).ToList();
        }

        /// <summary>
        /// The player, as mayor, asks a party to govern with them. It accepts
        /// when it stands close enough and wants much the same
        /// (<see cref="CoalitionScore"/>), and has not left the government in
        /// the last year; its price (<see cref="CoalitionPrice"/>) becomes
        /// coalition terms with a deadline, and a department it waits to run.
        /// </summary>
        public bool ProposeCoalition(int partyId, out string reason)
        {
            reason = null;
            if (!PlayerIsMayor || partyId < 0 || partyId >= m_Parties.Count || partyId == PlayerPartyId || m_Coalition.Contains(partyId))
            {
                reason = Translations.Mark("Not possible now");
                return false;
            }

            if (m_LeftGovernment.TryGetValue(partyId, out long left) && Day - left < CoalitionWaitDays)
            {
                reason = Translations.Mark("They left your government less than a year ago");
                return false;
            }

            Party party = m_Parties[partyId];
            int score = CoalitionScore(party);
            if (score < 0)
            {
                reason = score - GoalsInCommon(party) >= 0 ? Translations.Mark("They want too much that you are against") : Translations.Mark("They stand too far from you");
                // TRANSLATORS: A text in the politics world. {0} is a value; {1} is a value
                Publish(NewsKind.Coalition, "{0} refuses to govern with {1}", -1, 0, 1, args: new[] { party.Name, PlayerParty.Name });
                return false;
            }

            List<PromiseSpec> price = CoalitionPrice(party, out PartnerDepartment department, out string office);
            m_Coalition.Add(partyId);
            m_Partners[partyId] = new CoalitionPartner { PartyId = partyId, SinceDay = Day, Department = department, Office = office };
            foreach (PromiseSpec goal in price)
            {
                AddPromise(PlayerPartyId, goal, coalitionWith: partyId);
            }

            // TRANSLATORS: A text in the politics world. {0} is a value; {1} is a value
            Publish(NewsKind.Coalition, "{0} joins {1} in government", PlayerPartyId, 0, 1, args: new[] { party.Name, PlayerParty.Name });
            return true;
        }

        /// <summary>The player, as mayor, ends the coalition with a party. It costs trust, and the party will not be back for a year (issue #1789).</summary>
        public bool EndCoalition(int partyId)
        {
            if (!PlayerIsMayor || partyId == PlayerPartyId || !LeaveGovernment(partyId))
            {
                return false;
            }

            LoseTrust(PlayerParty, CoalitionBreakTrustBp);
            // TRANSLATORS: A text in the politics world. {0} is a value
            Publish(NewsKind.Coalition, "{0} leaves the government", -1, 0, 1, args: m_Parties[partyId].Name);
            return true;
        }

        void LoseTrust(Party party, int bp)
        {
            if (!AlwaysPopular) party.TrustBp = Math.Min(party.TrustBp, Math.Max(500, party.TrustBp - bp));
        }

        /// <summary>A party goes, with its terms and its colleague in office; false when it was not in the government.</summary>
        internal bool LeaveGovernment(int partyId)
        {
            if (partyId == MayorPartyId || !m_Coalition.Remove(partyId)) return false;
            DropCoalitionTerms(partyId);
            VacateOfficeOf(PartnerOf(partyId));
            m_Partners.Remove(partyId);
            if (PlayerIsMayor) m_LeftGovernment[partyId] = Day;
            return true;
        }

        void VacateOfficeOf(CoalitionPartner p)
        {
            if (p != null && RunsItsDepartment(p)) m_Services.Offices.Vacate(p.Office, p.Department);
        }

        void DropCoalitionTerms(int partyId)
        {
            foreach (Promise pr in m_Promises)
            {
                if (pr.CoalitionTerm && pr.WithParty == partyId && pr.Status == PromiseStatus.Open)
                {
                    pr.Status = PromiseStatus.Lapsed;
                    pr.SettledDay = Day;
                }
            }
        }

        /// <summary>A new government after an election or a motion: the old partners' colleagues leave their offices, and the new partners start afresh.</summary>
        void RenewPartners()
        {
            foreach (CoalitionPartner p in m_Partners.Values) VacateOfficeOf(p);
            m_Partners.Clear();
            NotePartners();
        }

        /// <summary>
        /// Partners with no record (an AI mayor's, or from a save before version 19) get one from today. The player's
        /// party, in another mayor's government since it backed a motion, gets none: it neither warns nor leaves by itself.
        /// </summary>
        void NotePartners()
        {
            foreach (int id in m_Coalition)
            {
                if (id != MayorPartyId && id != PlayerPartyId && !m_Partners.ContainsKey(id)) m_Partners[id] = new CoalitionPartner { PartyId = id, SinceDay = Day };
            }
        }

        /// <summary>A party's line as an agenda other systems carry out (<see cref="MayorAgenda"/>): what it wants built, then where it stands.</summary>
        public List<string> AgendaOf(Party party)
        {
            var agenda = new List<string>();
            foreach (PromiseSpec goal in party.Goals)
            {
                if (goal.Kind == PromiseKind.Build) agenda.Add("build:" + goal.Target);
            }

            foreach (Axis a in new[] { Axis.Economy, Axis.Environment, Axis.Growth, Axis.Social })
            {
                agenda.Add(FormattableString.Invariant($"stance:{a.ToString().ToLowerInvariant()}:{party.Ideology[a]}"));
            }

            return agenda;
        }

        // ------------------------------------------------------------------ the quarter's review

        /// <summary>What a partner makes of the government today (issue #1790).</summary>
        public PartnerMood MoodOf(CoalitionPartner partner)
        {
            var mood = new PartnerMood { Approval = Electorate.Electors == 0 ? 0 : PMath.Clamp((ApprovalBp - 5_000) / 200, -25, 25) };
            foreach (Promise p in m_Promises)
            {
                if (!IsTermOf(p, partner)) continue;
                if (p.Status == PromiseStatus.Kept)
                {
                    mood.Terms += 20;
                }
                else if (IsToDo(p))
                {
                    // From halfway to its deadline; as it runs out the partner warns of it, whatever its mood (ReviewPartners).
                    if (ProgressOf(p).Met) mood.Terms += 10;
                    else if ((Day - p.MadeDay) * 2 >= p.DueDay - p.MadeDay) mood.Terms -= 20;
                }
            }

            mood.Terms = PMath.Clamp(mood.Terms, -60, 40);
            Ideology line = m_Parties[partner.PartyId].Ideology;
            foreach (Proposal p in m_Proposals)
            {
                bool mayors = p.SponsorParty < 0 || p.SponsorParty == MayorPartyId;
                if (!mayors || p.Stage != ProposalStage.Enacted || p.Vote == null || p.SettledDay <= Day - 92 || p.SettledDay < partner.SinceDay) continue;
                int agreement = line.Agreement(p.Stance);
                if (agreement <= -15) mood.Votes -= 15;
                else if (agreement >= 15) mood.Votes += 10;
            }

            mood.Votes = PMath.Clamp(mood.Votes, -45, 30);
            if (partner.Department != PartnerDepartment.None)
            {
                mood.Department = RunsItsDepartment(partner) ? 15 : Day - partner.SinceDay < DepartmentPatienceDays || ColleaguePutToVote(partner) ? 0 : -20;
            }

            return mood;
        }

        /// <summary>A term of the partner's in the government of today.</summary>
        bool IsTermOf(Promise p, CoalitionPartner partner) =>
            p.CoalitionTerm && p.WithParty == partner.PartyId && p.PartyId == MayorPartyId && p.MadeDay >= partner.SinceDay;

        /// <summary>An open promise to do something; not to do a thing (raise a tax, borrow) is judged when it is done.</summary>
        static bool IsToDo(Promise p) => p.Status == PromiseStatus.Open && p.Spec.Kind != PromiseKind.FreezeTax && p.Spec.Kind != PromiseKind.NoNewDebt;

        /// <summary>The mayor put the partner's colleague up for the office, and it is the elected body that has not agreed (yet): no fault of the mayor's.</summary>
        bool ColleaguePutToVote(CoalitionPartner partner)
        {
            string colleague = ProposalMatter.OfficePrefix(partner.Office, 0, GovernanceActors.Ai);
            return m_Proposals.Concat(m_SettledHistory).Any(p => p.Kind == GovernanceDecisions.Appointment && p.SubmittedDay >= partner.SinceDay
                && (p.IsOpen || p.Stage == ProposalStage.Rejected || p.Stage == ProposalStage.StruckDown)
                && p.Matter.Id != null && p.Matter.Id.StartsWith(colleague, StringComparison.Ordinal));
        }

        /// <summary>
        /// On the first day of each quarter every partner judges the mayor: one that has had enough says so, and one
        /// that said so a quarter ago and still has leaves (issue #1790). A term not met by its deadline ends the
        /// coalition that day (<see cref="SettlePromise"/>), however content the partner is otherwise: so it warns of
        /// one at the last review a quarter before, and that warning stands until the term is met.
        /// </summary>
        void ReviewPartners(int year, int month)
        {
            NotePartners();
            long nextReview = month > 9 ? GameCalendar.DaysFromCivil(year + 1, month - 9, 1) : GameCalendar.DaysFromCivil(year, month + 3, 1);
            foreach (CoalitionPartner partner in m_Partners.Values.ToList())
            {
                Party party = m_Parties[partner.PartyId];
                bool fedUp = MoodOf(partner).Sum < PartnerPatience;
                List<Promise> runningOut = m_Promises.Where(p => IsTermOf(p, partner) && IsToDo(p)
                    && p.DueDay < nextReview + PartnerNoticeDays && !ProgressOf(p).Met).ToList();
                if (runningOut.Count > 0 && !(fedUp && partner.Warned))
                {
                    foreach (Promise p in runningOut)
                    {
                        // Once for each: later reviews are nearer to the deadline than this.
                        if (partner.Warned && p.DueDay - Day < PartnerNoticeDays) continue;
                        // TRANSLATORS: News: a coalition partner will leave the government when the deadline of what it was promised passes. {0} is the party's name; {1} is the promise ("Build a park")
                        Publish(NewsKind.Coalition, "{0} warns the mayor: it will leave the government unless this is done in time: {1}", -1, 0, 2, args: new object[] { party.Name, TextOf(p.Spec) });
                    }

                    if (!partner.Warned) partner.WarnedDay = Day;
                    continue;
                }

                if (!fedUp)
                {
                    if (partner.Warned)
                    {
                        partner.WarnedDay = CoalitionPartner.NotWarned;
                        // TRANSLATORS: News: a coalition partner that had threatened to leave the government is content again. {0} is the party's name
                        Publish(NewsKind.Coalition, "{0} is content to stay in the government", -1, 0, 1, args: party.Name);
                    }

                    continue;
                }

                if (!partner.Warned)
                {
                    partner.WarnedDay = Day;
                    // TRANSLATORS: News: a coalition partner is unhappy with the mayor and will leave the government in three months unless things change. {0} is the party's name
                    Publish(NewsKind.Coalition, "{0} warns the mayor: it will leave the government in three months unless things change", -1, 0, 2, args: party.Name);
                    continue;
                }

                LeaveGovernment(partner.PartyId);
                LoseTrust(MayorParty, CoalitionBreakTrustBp);
                // TRANSLATORS: News: a coalition partner that had warned the mayor leaves the government. {0} is the party's name
                Publish(NewsKind.Coalition, "{0} has had enough and leaves the government", MayorPartyId, -1_500, 2, args: party.Name);
            }
        }

        /// <summary>
        /// A partner running the treasury moves the municipal taxes halfway to its own line each January, as the
        /// mayor's side's proposals: the player may still vote against one, or take it back.
        /// </summary>
        void PartnerTreasury()
        {
            CoalitionPartner partner = RunnerOf(PartnerDepartment.Treasury);
            if (partner == null) return;
            Party party = m_Parties[partner.PartyId];
            if (MoveTaxes(party) > 0)
            {
                // TRANSLATORS: News: the coalition partner who runs the town's treasury proposes to change the local taxes. {0} is the party's name
                Publish(NewsKind.Coalition, "{0}, in charge of the treasury, moves the local taxes towards its own line", -1, 0, 1, args: party.Name);
            }
        }

        // ------------------------------------------------------------------ saving

        /// <summary>Version 19: the partners (party, since, warned, department, office), then the parties that left the government and when.</summary>
        internal void WriteCoalition(BinaryWriter o)
        {
            o.Write(m_Partners.Count);
            foreach (CoalitionPartner p in m_Partners.Values)
            {
                o.Write(p.PartyId);
                o.Write(p.SinceDay);
                o.Write(p.WarnedDay);
                o.Write((byte)p.Department);
                WriteString(o, p.Office);
            }

            o.Write(m_LeftGovernment.Count);
            foreach (KeyValuePair<int, long> l in m_LeftGovernment)
            {
                o.Write(l.Key);
                o.Write(l.Value);
            }
        }

        void ReadCoalition(BinaryReader i)
        {
            int PartyOf(int id) => id >= 0 && id < m_Parties.Count ? id : throw new InvalidDataException($"politics save names party {id} in the coalition");
            m_Partners.Clear();
            int partners = BoundedRead.Count(i, 4 + 8 + 8 + 1 + 1, m_Parties.Count, "the mayor's partners");
            for (int k = 0; k < partners; k++)
            {
                var p = new CoalitionPartner
                {
                    PartyId = PartyOf(i.ReadInt32()), SinceDay = i.ReadInt64(), WarnedDay = i.ReadInt64(), Department = (PartnerDepartment)i.ReadByte(), Office = ReadString(i),
                };
                if (p.Department > PartnerDepartment.Services || (p.Office?.Length ?? 0) > MaxOfficeId)
                {
                    throw new InvalidDataException("politics save has a damaged coalition partner");
                }

                if (m_Coalition.Contains(p.PartyId)) m_Partners[p.PartyId] = p;
            }

            m_LeftGovernment.Clear();
            int left = BoundedRead.Count(i, 4 + 8, m_Parties.Count, "the parties that left the government");
            for (int k = 0; k < left; k++)
            {
                int id = PartyOf(i.ReadInt32());
                m_LeftGovernment[id] = i.ReadInt64();
            }
        }
    }
}
