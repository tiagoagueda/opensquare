using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Chronicle;

namespace OpenSquare.Core.Politics
{
    /// <summary>How a term ended.</summary>
    public enum TermEnd : byte
    {
        /// <summary>Still running.</summary>
        Ongoing,
        Election,
        NoConfidence,
    }

    /// <summary>One mayor's term (issue #656): the party that held the office and what it did with it.</summary>
    public sealed class TermRecord
    {
        /// <summary>The <see cref="StartDay"/> of a term from before records began (a save from before them).</summary>
        public const long UnknownDay = long.MinValue;

        /// <summary>The day numbers the term ran from and to.</summary>
        public long StartDay = UnknownDay, EndDay;

        public int PartyId;

        /// <summary>The average of the monthly approval through the term, and its best and last; -1 when nothing was recorded.</summary>
        public int ApprovalBp = -1, BestApprovalBp = -1, EndApprovalBp = -1;

        /// <summary>The mayor's party's promises judged during the term.</summary>
        public int Kept, Broken;

        public TermEnd How;
    }

    /// <summary>A mayor's legacy across the player's terms.</summary>
    public readonly struct LegacySummary
    {
        public readonly int Terms, Comebacks, Kept, Broken, Landmarks;

        /// <summary>The best approval reached in any of the player's terms; -1 when nothing was recorded.</summary>
        public readonly int BestApprovalBp;

        public LegacySummary(int terms, int comebacks, int kept, int broken, int landmarks, int bestApprovalBp)
        {
            Terms = terms;
            Comebacks = comebacks;
            Kept = kept;
            Broken = broken;
            Landmarks = landmarks;
            BestApprovalBp = bestApprovalBp;
        }

        /// <summary>The share of judged promises that were kept, 0 to 10 000; -1 when none were judged.</summary>
        public int KeptShareBp => Kept + Broken == 0 ? -1 : (int)(Kept * 10_000L / (Kept + Broken));
    }

    /// <summary>
    /// Reads a list of terms, oldest first (<see cref="PoliticsWorld.LegacyTerms"/>),
    /// and the chronicle's big builds. Reads only.
    /// </summary>
    public static class MayorLegacy
    {
        /// <summary>The player won the office back: a term of theirs after one of somebody else's.</summary>
        public static bool IsComeback(IReadOnlyList<TermRecord> terms, int index, int playerParty) =>
            index > 0 && index < terms.Count && terms[index].PartyId == playerParty && terms[index - 1].PartyId != playerParty;

        /// <summary>
        /// The big builds of a term: from its first day up to the day it ended
        /// (that day's builds belong to the next one), in the order built.
        /// </summary>
        public static List<ChronicleEvent> Landmarks(IReadOnlyList<ChronicleEvent> events, TermRecord term)
        {
            var found = new List<ChronicleEvent>();
            if (events == null) return found;
            for (int i = 0; i < events.Count; i++)
            {
                ChronicleEvent e = events[i];
                if (e.Kind != ChronicleKind.BigBuild) continue;
                long day = GameCalendar.DayNumber(e.CalendarMs);
                if (term.StartDay != TermRecord.UnknownDay && day < term.StartDay) continue;
                if (term.How == TermEnd.Ongoing ? day > term.EndDay : day >= term.EndDay) continue;
                found.Add(e);
            }

            return found;
        }

        /// <summary>The player's terms added up.</summary>
        public static LegacySummary Summarise(IReadOnlyList<TermRecord> terms, int playerParty, IReadOnlyList<ChronicleEvent> events)
        {
            int count = 0, comebacks = 0, kept = 0, broken = 0, landmarks = 0, best = -1;
            for (int i = 0; i < terms.Count; i++)
            {
                TermRecord t = terms[i];
                if (t.PartyId != playerParty) continue;
                count++;
                if (IsComeback(terms, i, playerParty)) comebacks++;
                kept += t.Kept;
                broken += t.Broken;
                landmarks += Landmarks(events, t).Count;
                best = Math.Max(best, t.BestApprovalBp);
            }

            return new LegacySummary(count, comebacks, kept, broken, landmarks, best);
        }
    }
}
