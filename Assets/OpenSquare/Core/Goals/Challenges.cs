using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Achievements;

namespace OpenSquare.Core.Goals
{
    /// <summary>One part of a challenge's goal: a statistic at least or at most a value, in the units scripts see (fractions, euros).</summary>
    public readonly struct GoalPart
    {
        public readonly string Stat;
        public readonly bool AtMost;
        public readonly double Target;

        public GoalPart(string stat, bool atMost, double target)
        {
            Stat = stat;
            AtMost = atMost;
            Target = target;
        }

        public bool Holds(double value) => AtMost ? value <= Target : value >= Target;
    }

    /// <summary>
    /// A goal the state or region offers the city (issue #651), as a ruleset
    /// declares it in its <c>challenges</c> list (docs/RULESETS.md
    /// "Challenges"): met by its deadline, it pays <see cref="RewardCents"/>
    /// in full; missed, it costs nothing.
    /// </summary>
    public sealed class ChallengeRule
    {
        /// <summary>Unique within the ruleset, snake_case.</summary>
        public string Id = string.Empty;

        /// <summary>What it asks, in English, to translate.</summary>
        public string Name = string.Empty;

        /// <summary>The Lucide icon the card shows for it.</summary>
        public string Picture = "trophy";

        /// <summary>Every part must hold.</summary>
        public IReadOnlyList<GoalPart> Goal = Array.Empty<GoalPart>();

        /// <summary>When the state offers it; null for always.</summary>
        public AchievementCondition OfferWhen;

        public int DeadlineMonths = 48;
        public long RewardCents;

        /// <summary>Years before it is offered again after it is declined, missed or left to lapse.</summary>
        public int CooldownYears = 3;

        /// <summary>Who offers it when not the ruleset (issue #811): a <see cref="ChallengeSources"/> name, such as "recovery"; empty for the ruleset.</summary>
        public string Origin = string.Empty;

        /// <summary>Offered at the next monthly check, whatever the gap since the last offer (issue #811); it still waits for a free place among the open offers.</summary>
        public bool Urgent;

        /// <summary>The longest id a ruleset may give.</summary>
        public const int MaxRulesetIdLength = 48;

        /// <summary>The longest id of any challenge (it travels in commands and saves): a plugin's has the plugin's own id before it.</summary>
        public const int MaxIdLength = 160;
    }

    /// <summary>How far a goal is from being met.</summary>
    public static class ChallengeProgress
    {
        /// <summary>
        /// 0 to 10 000: the lowest of the parts' shares of their targets (a
        /// value at most a target counts as the target over the value). A
        /// statistic nothing provides counts as 0. 10 000 means met.
        /// </summary>
        public static int Of(IReadOnlyList<GoalPart> goal, Func<string, double?> read)
        {
            if (goal == null || goal.Count == 0) return 0;
            int lowest = 10_000;
            foreach (GoalPart part in goal)
            {
                double? v = read(part.Stat);
                int bp;
                if (v == null) bp = 0;
                else if (part.Holds(v.Value)) bp = 10_000;
                else if (part.AtMost) bp = v.Value <= 0 ? 0 : Share(part.Target / v.Value);
                else bp = part.Target <= 0 ? 10_000 : Share(v.Value / part.Target);
                if (bp < lowest) lowest = bp;
            }

            return lowest;
        }

        /// <summary>Whether every part holds; never for an empty goal.</summary>
        public static bool Met(IReadOnlyList<GoalPart> goal, Func<string, double?> read)
        {
            if (goal == null || goal.Count == 0) return false;
            foreach (GoalPart part in goal)
            {
                if (!(read(part.Stat) is double v) || !part.Holds(v)) return false;
            }

            return true;
        }

        // Below 10 000 while not met, so a bar is never full before the goal is.
        static int Share(double fraction) => (int)Math.Max(0, Math.Min(9_999, Math.Floor(fraction * 10_000.0)));
    }

    /// <summary>Where a challenge stands.</summary>
    public enum ChallengeState : byte
    {
        Offered = 0,
        Accepted = 1,
        Met = 2,
        Missed = 3,
        Declined = 4,

        /// <summary>Offered and never answered, or withdrawn because the ruleset no longer has it.</summary>
        Lapsed = 5,
    }

    /// <summary>One challenge offered to the city, open or settled.</summary>
    public sealed class ChallengeEntry
    {
        public string Id = string.Empty;
        public ChallengeState State;

        /// <summary>Months since January 1970 (<c>GameCalendar.MonthNumber</c>).</summary>
        public int OfferedMonth;
        public int AcceptedMonth;

        /// <summary>The month it is judged in at the latest; set when accepted.</summary>
        public int DeadlineMonth;
        public int ClosedMonth;

        /// <summary>What the offer said, kept as offered even if the ruleset changes.</summary>
        public long RewardCents;
        public int DeadlineMonths;
        public int CooldownYears;

        public bool IsOpen => State == ChallengeState.Offered || State == ChallengeState.Accepted;

        public ChallengeEntry Copy() => (ChallengeEntry)MemberwiseClone();
    }

    /// <summary>
    /// The city's challenges (issue #651): the open offers, those accepted,
    /// the latest settled ones, when each may be offered again, and how many
    /// were met. Changed only by the challenge commands, so every machine
    /// keeps the same book. Unity-free; saved in <c>goals.challenges</c>.
    /// </summary>
    public sealed class ChallengeBook
    {
        /// <summary>Open offers at most at once.</summary>
        public const int MaxOffers = 2;

        /// <summary>Accepted challenges at most at once.</summary>
        public const int MaxAccepted = 3;

        /// <summary>An offer not answered within this many months lapses.</summary>
        public const int LapseMonths = 3;

        /// <summary>A new offer comes this many months after the last at the soonest: a few a year.</summary>
        public const int OfferGapMonths = 3;

        /// <summary>Settled challenges kept for the budget panel.</summary>
        public const int HistoryKept = 24;

        readonly List<ChallengeEntry> m_Open = new List<ChallengeEntry>();
        readonly List<ChallengeEntry> m_History = new List<ChallengeEntry>();
        readonly SortedDictionary<string, int> m_CooldownUntil = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly SortedSet<string> m_EverMet = new SortedSet<string>(StringComparer.Ordinal);

        /// <summary>Offers and accepted challenges, oldest offer first.</summary>
        public IReadOnlyList<ChallengeEntry> Open => m_Open;

        /// <summary>Settled challenges, latest last.</summary>
        public IReadOnlyList<ChallengeEntry> History => m_History;

        /// <summary>Challenges met in this game.</summary>
        public int MetCount { get; private set; }

        /// <summary>What they paid, cents.</summary>
        public long PaidCents { get; private set; }

        /// <summary>The month of the latest offer, or <see cref="int.MinValue"/> before the first.</summary>
        public int LastOfferMonth { get; private set; } = int.MinValue;

        /// <summary>Changes with every change, for views.</summary>
        public int Revision { get; private set; }

        public int OfferCount => Count(ChallengeState.Offered);
        public int AcceptedCount => Count(ChallengeState.Accepted);

        int Count(ChallengeState state)
        {
            int n = 0;
            foreach (ChallengeEntry e in m_Open)
            {
                if (e.State == state) n++;
            }

            return n;
        }

        /// <summary>The open entry of a challenge, or null.</summary>
        public ChallengeEntry Find(string id)
        {
            foreach (ChallengeEntry e in m_Open)
            {
                if (e.Id == id) return e;
            }

            return null;
        }

        /// <summary>Whether a challenge may be offered in a month: not open, never met, not cooling down.</summary>
        public bool MayOffer(string id, int month) =>
            Find(id) == null && !m_EverMet.Contains(id) && (!m_CooldownUntil.TryGetValue(id, out int until) || month >= until);

        /// <summary>The month a challenge may be offered again, if it is cooling down.</summary>
        public int? CoolingUntil(string id) => m_CooldownUntil.TryGetValue(id, out int until) ? until : (int?)null;

        /// <summary>Records an offer. False when it may not be offered or the offers are full.</summary>
        public bool Offer(string id, int month, long rewardCents, int deadlineMonths, int cooldownYears)
        {
            if (string.IsNullOrEmpty(id) || !MayOffer(id, month) || OfferCount >= MaxOffers) return false;
            m_Open.Add(new ChallengeEntry
            {
                Id = id, State = ChallengeState.Offered, OfferedMonth = month,
                RewardCents = Math.Max(0, rewardCents), DeadlineMonths = Math.Max(1, deadlineMonths), CooldownYears = Math.Max(0, cooldownYears),
            });
            LastOfferMonth = month;
            Revision++;
            return true;
        }

        /// <summary>Why an open offer cannot be accepted now (in English, to translate), or null.</summary>
        public string WhyNotAccept(string id)
        {
            ChallengeEntry e = Find(id);
            if (e == null || e.State != ChallengeState.Offered) return "There is no such offer.";
            if (AcceptedCount >= MaxAccepted) return "Three challenges are under way already.";
            return null;
        }

        /// <summary>Accepts an offer: its deadline runs from this month. Returns the refusal (English), or null.</summary>
        public string Accept(string id, int month)
        {
            string why = WhyNotAccept(id);
            if (why != null) return why;
            ChallengeEntry e = Find(id);
            e.State = ChallengeState.Accepted;
            e.AcceptedMonth = month;
            e.DeadlineMonth = month + e.DeadlineMonths;
            Revision++;
            return null;
        }

        /// <summary>Settles an open challenge. Returns the settled entry, or null when it was not open (or the outcome is not a settlement).</summary>
        public ChallengeEntry Close(string id, ChallengeState outcome, int month)
        {
            if (outcome == ChallengeState.Offered || outcome == ChallengeState.Accepted) return null;
            ChallengeEntry e = Find(id);
            if (e == null) return null;
            if (outcome == ChallengeState.Met && e.State != ChallengeState.Accepted) return null;
            if (outcome == ChallengeState.Declined && e.State != ChallengeState.Offered) return null;
            m_Open.Remove(e);
            e.State = outcome;
            e.ClosedMonth = month;
            if (outcome == ChallengeState.Met)
            {
                MetCount++;
                PaidCents += e.RewardCents;
                m_EverMet.Add(id);
            }
            else
            {
                m_CooldownUntil[id] = month + 12 * e.CooldownYears;
            }

            m_History.Add(e);
            if (m_History.Count > HistoryKept) m_History.RemoveRange(0, m_History.Count - HistoryKept);
            Revision++;
            return e;
        }

        // ---------- Saves (goals.challenges) ----------

        public void Write(BinaryWriter o)
        {
            o.Write(MetCount);
            o.Write(PaidCents);
            o.Write(LastOfferMonth);
            o.Write(m_Open.Count);
            foreach (ChallengeEntry e in m_Open) WriteEntry(o, e);
            o.Write(m_History.Count);
            foreach (ChallengeEntry e in m_History) WriteEntry(o, e);
            o.Write(m_CooldownUntil.Count);
            foreach (KeyValuePair<string, int> kv in m_CooldownUntil)
            {
                o.Write(kv.Key);
                o.Write(kv.Value);
            }

            o.Write(m_EverMet.Count);
            foreach (string id in m_EverMet) o.Write(id);
        }

        static void WriteEntry(BinaryWriter o, ChallengeEntry e)
        {
            o.Write(e.Id);
            o.Write((byte)e.State);
            o.Write(e.OfferedMonth);
            o.Write(e.AcceptedMonth);
            o.Write(e.DeadlineMonth);
            o.Write(e.ClosedMonth);
            o.Write(e.RewardCents);
            o.Write(e.DeadlineMonths);
            o.Write(e.CooldownYears);
        }

        /// <summary>The most entries of any list a save may hold; counts from a file are checked first.</summary>
        public const int MaxEntries = 4096;

        /// <summary>Reads <see cref="Write"/>; throws <see cref="InvalidDataException"/> on a damaged list.</summary>
        public static ChallengeBook Read(BinaryReader i)
        {
            var book = new ChallengeBook
            {
                MetCount = Math.Max(0, i.ReadInt32()),
                PaidCents = i.ReadInt64(),
                LastOfferMonth = i.ReadInt32(),
            };
            int open = Count(i, "open challenges");
            for (int k = 0; k < open; k++)
            {
                ChallengeEntry e = ReadEntry(i);
                if (e.IsOpen && book.Find(e.Id) == null) book.m_Open.Add(e);
            }

            int history = Count(i, "settled challenges");
            for (int k = 0; k < history; k++)
            {
                ChallengeEntry e = ReadEntry(i);
                if (!e.IsOpen) book.m_History.Add(e);
            }

            if (book.m_History.Count > HistoryKept) book.m_History.RemoveRange(0, book.m_History.Count - HistoryKept);
            int cooling = Count(i, "challenge cooldowns");
            for (int k = 0; k < cooling; k++) book.m_CooldownUntil[Id(i)] = i.ReadInt32();
            int met = Count(i, "challenges met");
            for (int k = 0; k < met; k++) book.m_EverMet.Add(Id(i));
            return book;
        }

        static int Count(BinaryReader i, string what)
        {
            int n = i.ReadInt32();
            if (n < 0 || n > MaxEntries) throw new InvalidDataException($"{n} {what} is not from 0 to {MaxEntries}");
            return n;
        }

        static string Id(BinaryReader i)
        {
            string id = i.ReadString();
            if (id.Length == 0 || id.Length > ChallengeRule.MaxIdLength) throw new InvalidDataException("a challenge id is empty or too long");
            return id;
        }

        static ChallengeEntry ReadEntry(BinaryReader i)
        {
            var e = new ChallengeEntry { Id = Id(i) };
            byte state = i.ReadByte();
            if (state > (byte)ChallengeState.Lapsed) throw new InvalidDataException($"unknown challenge state {state}");
            e.State = (ChallengeState)state;
            e.OfferedMonth = i.ReadInt32();
            e.AcceptedMonth = i.ReadInt32();
            e.DeadlineMonth = i.ReadInt32();
            e.ClosedMonth = i.ReadInt32();
            e.RewardCents = Math.Max(0, i.ReadInt64());
            e.DeadlineMonths = Math.Max(1, i.ReadInt32());
            e.CooldownYears = Math.Max(0, i.ReadInt32());
            return e;
        }
    }

    /// <summary>What the monthly check decides about one challenge.</summary>
    public readonly struct ChallengeAction
    {
        public readonly string Id;

        /// <summary><see cref="ChallengeState.Offered"/> for a new offer, else the settlement.</summary>
        public readonly ChallengeState Outcome;

        /// <summary>The rule offered (for an offer), else null.</summary>
        public readonly ChallengeRule Rule;

        public ChallengeAction(string id, ChallengeState outcome, ChallengeRule rule = null)
        {
            Id = id;
            Outcome = outcome;
            Rule = rule;
        }

        public override string ToString() => Id + " " + Outcome;
    }

    /// <summary>
    /// The monthly check (issue #651): settles accepted challenges that are
    /// met or past their deadline, lets unanswered offers lapse, then offers
    /// the urgent rules there is room for (issue #811) and, with none, makes
    /// at most one other offer. No randomness: rules are looked at in their
    /// order, starting at the month number's place in the list, so the offers
    /// rotate. Unity-free; the system turns the actions into rules commands.
    /// </summary>
    public static class ChallengePlanner
    {
        public static List<ChallengeAction> Month(ChallengeBook book, IReadOnlyList<ChallengeRule> rules, int month, Func<string, double?> read)
        {
            var actions = new List<ChallengeAction>();
            if (book == null) return actions;
            rules ??= Array.Empty<ChallengeRule>();
            int offers = 0;
            foreach (ChallengeEntry e in book.Open)
            {
                ChallengeRule rule = Find(rules, e.Id);
                if (e.State == ChallengeState.Accepted)
                {
                    if (rule == null) actions.Add(new ChallengeAction(e.Id, ChallengeState.Lapsed));
                    else if (ChallengeProgress.Met(rule.Goal, read)) actions.Add(new ChallengeAction(e.Id, ChallengeState.Met));
                    else if (month >= e.DeadlineMonth) actions.Add(new ChallengeAction(e.Id, ChallengeState.Missed));
                }
                else if (e.State == ChallengeState.Offered)
                {
                    if (rule == null || month >= e.OfferedMonth + ChallengeBook.LapseMonths) actions.Add(new ChallengeAction(e.Id, ChallengeState.Lapsed));
                    else offers++;
                }
            }

            if (rules.Count == 0 || offers >= ChallengeBook.MaxOffers) return actions;
            bool urgent = false;
            foreach (ChallengeRule rule in rules)
            {
                if (!rule.Urgent || offers >= ChallengeBook.MaxOffers || !Offerable(book, rule, month, read)) continue;
                actions.Add(new ChallengeAction(rule.Id, ChallengeState.Offered, rule));
                offers++;
                urgent = true;
            }

            if (urgent) return actions;
            if (book.LastOfferMonth != int.MinValue && month < book.LastOfferMonth + ChallengeBook.OfferGapMonths) return actions;
            int start = (int)(((long)month % rules.Count + rules.Count) % rules.Count);
            for (int k = 0; k < rules.Count; k++)
            {
                ChallengeRule rule = rules[(start + k) % rules.Count];
                if (!Offerable(book, rule, month, read)) continue;
                actions.Add(new ChallengeAction(rule.Id, ChallengeState.Offered, rule));
                break;
            }

            return actions;
        }

        static bool Offerable(ChallengeBook book, ChallengeRule rule, int month, Func<string, double?> read) =>
            book.MayOffer(rule.Id, month) && (rule.OfferWhen == null || rule.OfferWhen.Holds(read))
            && !ChallengeProgress.Met(rule.Goal, read); // nothing to do for it: no free money

        static ChallengeRule Find(IReadOnlyList<ChallengeRule> rules, string id)
        {
            foreach (ChallengeRule r in rules)
            {
                if (r.Id == id) return r;
            }

            return null;
        }
    }
}
