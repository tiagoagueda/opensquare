using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Goals
{
    /// <summary>
    /// The recovery goal (issue #769; docs/design/DISASTERS.md, "The recovery
    /// goal"): after a declared calamity the state offers a grant, a quarter
    /// of what the city has to repair, paid if nearly everything the disaster
    /// damaged is repaired within two years. It is a challenge
    /// (<see cref="ChallengeSources"/>), one at a time, the oldest calamity
    /// first. Worked out from the damage records and the challenge book, so
    /// it saves nothing of its own.
    /// </summary>
    public static class RecoveryGoalRules
    {
        public const string Source = "recovery";

        /// <summary>A recovery challenge's id is this and the damage event's id.</summary>
        public const string IdPrefix = "rebuild_";

        /// <summary>The statistic the goal reads: the share repaired of the calamity the goal is about.</summary>
        public const string Stat = "rebuilt_share";

        public const int DeadlineMonths = 24;

        /// <summary>The grant, as a share of the event's public loss, bp.</summary>
        public const int RewardShareBp = 2_500;

        /// <summary>The most a grant pays, cents: what an offer may carry (<c>OfferChallengeCommand</c>).</summary>
        public const long MaxRewardCents = 1_000_000_000_000L;

        /// <summary>The share of the things damaged that must be repaired, bp.</summary>
        public const int TargetBp = 9_000;

        /// <summary>One offer per calamity: declined, missed or unanswered, it is not made again.</summary>
        public const int CooldownYears = 100;

        /// <summary>Repaired (or cleared away) of everything the event damaged, bp; all of it for an event forgotten.</summary>
        public static int RepairedBp(DamageEvent e) =>
            e == null || e.Damaged <= 0 ? 10_000 : (int)((long)Math.Max(0, Math.Min(e.Damaged, e.Damaged - e.Open)) * 10_000 / e.Damaged);

        public static long RewardCents(DamageEvent e) => e == null ? 0 : Math.Min(MaxRewardCents, e.PublicLossCents / 10_000 * RewardShareBp);

        static bool TryEventId(string challengeId, out int id)
        {
            id = 0;
            return challengeId != null && challengeId.StartsWith(IdPrefix, StringComparison.Ordinal)
                && int.TryParse(challengeId.Substring(IdPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id);
        }

        /// <summary>
        /// The event the goal is about now: that of the open recovery
        /// challenge, else the oldest calamity still to rebuild that has not
        /// been offered. <paramref name="eventId"/> is 0 for none; the event
        /// itself may be null when its record is gone.
        /// </summary>
        public static DamageEvent Focus(CityDamage city, ChallengeBook book, out int eventId)
        {
            eventId = 0;
            if (book != null)
            {
                foreach (ChallengeEntry c in book.Open)
                {
                    if (TryEventId(c.Id, out int id))
                    {
                        eventId = id;
                        return city?.Event(id);
                    }
                }
            }

            if (city == null) return null;
            foreach (DamageEvent e in city.Events)
            {
                if (!e.Declared || e.Over || e.Open <= 0 || RewardCents(e) <= 0 || RepairedBp(e) >= TargetBp) continue;
                if (book != null && !book.MayOffer(IdPrefix + e.Id, int.MinValue)) continue;
                eventId = e.Id;
                return e;
            }

            return null;
        }

        /// <summary>What <see cref="Stat"/> reads, bp.</summary>
        public static long ShareNow(CityDamage city, ChallengeBook book)
        {
            DamageEvent e = Focus(city, book, out int id);
            return id == 0 ? 0 : RepairedBp(e);
        }

        /// <summary>
        /// The recovery challenges in force: the one to offer or under way, and
        /// the settled ones, so their words are still there in the history
        /// (their cooldown keeps them from being offered again).
        /// </summary>
        public static List<ChallengeRule> Rules(CityDamage city, ChallengeBook book)
        {
            var rules = new List<ChallengeRule>();
            DamageEvent e = Focus(city, book, out int id);
            if (id != 0)
            {
                ChallengeEntry open = book?.Find(IdPrefix + id);
                // An offer whose rebuilding finished before it was taken up is withdrawn (it lapses).
                if (open != null && open.State == ChallengeState.Accepted || e != null && RepairedBp(e) < TargetBp)
                {
                    rules.Add(Rule(IdPrefix + id, RewardCents(e)));
                }
            }

            if (book != null)
            {
                foreach (ChallengeEntry c in book.History)
                {
                    if (TryEventId(c.Id, out _) && !rules.Exists(r => r.Id == c.Id)) rules.Add(Rule(c.Id, c.RewardCents));
                }
            }

            return rules;
        }

        static ChallengeRule Rule(string id, long rewardCents) => new ChallengeRule
        {
            Id = id,
            // TRANSLATORS: A goal offered after a disaster. Short text: keep the translation short too
            Name = Translations.Mark("Rebuild after the disaster"),
            Picture = "hammer",
            Goal = new[] { new GoalPart(Stat, false, TargetBp / 10_000.0) },
            DeadlineMonths = DeadlineMonths,
            RewardCents = rewardCents,
            CooldownYears = CooldownYears,
            Origin = string.Empty,
            Urgent = true,
        };
    }
}
