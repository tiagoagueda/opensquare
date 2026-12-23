using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Goals
{
    /// <summary>Where a goal card stands.</summary>
    public enum GoalCardState : byte
    {
        Open,
        Met,
        Missed,
    }

    /// <summary>
    /// A goal shown on the goal card that this feature's own rules judge
    /// (issue #811): a plugin's goal, the opposition's, a recovery's. The card
    /// only shows it. A goal that pays goes through the challenge book instead
    /// (<see cref="ChallengeSources"/>).
    /// </summary>
    public sealed class GoalCard
    {
        /// <summary>"source:id", unique.</summary>
        public string Id = string.Empty;

        /// <summary>Who provides it: "opposition", "recovery", "plugin:package/plugin".</summary>
        public string Source = string.Empty;

        /// <summary>The Lucide icon the row shows.</summary>
        public string Picture = "trophy";

        /// <summary>What it asks, in English, translated when it is shown; <see cref="Args"/> fill its placeholders.</summary>
        public string Words = string.Empty;

        public object[] Args = Array.Empty<object>();

        /// <summary>The package whose translations <see cref="Words"/> takes; empty for the game's own.</summary>
        public string Origin = string.Empty;

        /// <summary>0 to 10 000; -1 for no bar.</summary>
        public int ProgressBp = -1;

        /// <summary>The mouse-over, already translated; empty for the words alone.</summary>
        public string Detail = string.Empty;

        /// <summary>Calendar milliseconds; <see cref="long.MaxValue"/> for none.</summary>
        public long DeadlineMs = long.MaxValue;

        /// <summary>What meeting it brings, shown only; 0 for nothing.</summary>
        public long RewardCents;

        public GoalCardState State;

        public bool HasDeadline => DeadlineMs != long.MaxValue;
    }

    /// <summary>
    /// The goal card's providers (issue #811). A feature registers a reader
    /// under its source name and the card asks every one each five seconds.
    /// A reader only reads: it never changes the simulation. Register after
    /// SubsystemRegistration (which clears the list). Main thread.
    /// </summary>
    public static class GoalCards
    {
        static readonly SortedDictionary<string, Func<IReadOnlyList<GoalCard>>> s_Sources =
            new SortedDictionary<string, Func<IReadOnlyList<GoalCard>>>(StringComparer.Ordinal);

        /// <summary>Adds a source, or replaces the one of that name.</summary>
        public static void Register(string source, Func<IReadOnlyList<GoalCard>> read)
        {
            if (string.IsNullOrEmpty(source) || read == null) throw new ArgumentException("a goal source needs a name and a reader");
            s_Sources[source] = read;
        }

        public static void Unregister(string source)
        {
            if (source != null) s_Sources.Remove(source);
        }

        /// <summary>Every card, by source name and then in the source's own order; a card without an id, or one seen already, is left out.</summary>
        public static List<GoalCard> All()
        {
            var all = new List<GoalCard>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Func<IReadOnlyList<GoalCard>> read in s_Sources.Values)
            {
                IReadOnlyList<GoalCard> cards = read();
                if (cards == null) continue;
                foreach (GoalCard c in cards)
                {
                    if (c != null && !string.IsNullOrEmpty(c.Id) && seen.Add(c.Id)) all.Add(c);
                }
            }

            return all;
        }

        public static void Clear() => s_Sources.Clear();

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();
    }

    /// <summary>
    /// Challenges from elsewhere than the ruleset (issue #811): a recovery's
    /// goal with a grant, a plugin's list. The monthly check offers, settles
    /// and pays them as the ruleset's own. A source reads simulation state
    /// only, so every machine offers the same, and keeps returning a rule
    /// while its entry is open: one that disappears lapses. Register after
    /// SubsystemRegistration (which clears the list). Main thread.
    /// </summary>
    public static class ChallengeSources
    {
        static readonly SortedDictionary<string, Func<IReadOnlyList<ChallengeRule>>> s_Sources =
            new SortedDictionary<string, Func<IReadOnlyList<ChallengeRule>>>(StringComparer.Ordinal);

        /// <summary>Adds a source, or replaces the one of that name.</summary>
        public static void Register(string source, Func<IReadOnlyList<ChallengeRule>> rules)
        {
            if (string.IsNullOrEmpty(source) || rules == null) throw new ArgumentException("a challenge source needs a name and a reader");
            s_Sources[source] = rules;
        }

        public static void Unregister(string source)
        {
            if (source != null) s_Sources.Remove(source);
        }

        /// <summary>
        /// The rules in force: the ruleset's, then every source's by name. Of
        /// two with one id the first counts. The list itself when no source
        /// adds to it.
        /// </summary>
        public static IReadOnlyList<ChallengeRule> With(IReadOnlyList<ChallengeRule> ruleset)
        {
            ruleset ??= Array.Empty<ChallengeRule>();
            List<ChallengeRule> all = null;
            HashSet<string> ids = null;
            foreach (KeyValuePair<string, Func<IReadOnlyList<ChallengeRule>>> source in s_Sources)
            {
                IReadOnlyList<ChallengeRule> more = source.Value();
                if (more == null || more.Count == 0) continue;
                if (all == null)
                {
                    all = new List<ChallengeRule>(ruleset);
                    ids = new HashSet<string>(StringComparer.Ordinal);
                    foreach (ChallengeRule r in ruleset) ids.Add(r.Id);
                }

                foreach (ChallengeRule r in more)
                {
                    if (r == null || string.IsNullOrEmpty(r.Id) || r.Id.Length > ChallengeRule.MaxIdLength || !ids.Add(r.Id)) continue;
                    if (string.IsNullOrEmpty(r.Origin)) r.Origin = source.Key;
                    all.Add(r);
                }
            }

            return all ?? ruleset;
        }

        public static void Clear() => s_Sources.Clear();

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();
    }
}
