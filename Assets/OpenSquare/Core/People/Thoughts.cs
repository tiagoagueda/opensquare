using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;

namespace OpenSquare.Core.People
{
    /// <summary>What a thought is about: the part of life it comes from.</summary>
    public enum ThoughtCause : byte
    {
        Nothing,
        Homeless,
        Jobs,
        Rent,
        Debt,
        Quality,
        Commute,
        Health,
        Worship,
        Topic,
        School,
        Trip,
    }

    /// <summary>
    /// One sentence in a household's or a person's own voice (issue #680):
    /// an English template, marked for translation, with its plural when it
    /// counts something, and what it is about. The card writes it with
    /// <c>Translations.T</c> or <c>Translations.N</c>.
    /// </summary>
    public readonly struct Thought
    {
        public readonly string English;

        /// <summary>The plural template when the sentence counts (<see cref="Count"/>), else null.</summary>
        public readonly string EnglishPlural;

        /// <summary>What the plural counts (and the first value, {0}).</summary>
        public readonly long Count;

        /// <summary>Values for the template, {0} on; empty for none.</summary>
        public readonly object[] Args;

        public readonly ThoughtCause Cause;

        /// <summary>How much it weighs, in satisfaction points: negative for a complaint, positive for praise.</summary>
        public readonly int Weight;

        public Thought(string english, ThoughtCause cause, int weight, params object[] args)
        {
            English = english;
            EnglishPlural = null;
            Count = 0;
            Args = args ?? Array.Empty<object>();
            Cause = cause;
            Weight = weight;
        }

        public Thought(string singular, string plural, long count, ThoughtCause cause, int weight)
        {
            English = singular;
            EnglishPlural = plural;
            Count = count;
            Args = Array.Empty<object>();
            Cause = cause;
            Weight = weight;
        }

        public bool IsComplaint => Weight < 0;

        public override string ToString() => EnglishPlural != null && Count != 1 ? EnglishPlural : English;
    }

    /// <summary>What a household's thought is weighed from. Everything is read, nothing is changed.</summary>
    public struct ThoughtInputs
    {
        public uint HouseholdId;

        /// <summary>The satisfaction's parts (<c>HouseholdRules.SatisfactionPartsOf</c>).</summary>
        public SatisfactionParts Parts;

        public int Members;
        public int Working;
        public int Seeking;
        public int CommuteMinutes;

        public bool Sheltered;
        public bool OnNotice;
        public int HomelessMonths;

        /// <summary>The household's satisfaction per <see cref="Topic"/>, 0 to 10 000, from its opinion; null when politics do not run.</summary>
        public int[] TopicSatisfaction;

        /// <summary>Today's trips: one gave up (stuck, or no space to park), one cruised long for a space. Not yet recorded per household: false.</summary>
        public bool TripGaveUp;
        public bool CruisedForParking;
    }

    /// <summary>
    /// Residents' thoughts (issue #680; docs/design/SEEING_WHY.md): one
    /// sentence for a household, the heaviest cause of its satisfaction, good
    /// or bad, weighed by the points the score itself gives it
    /// (<see cref="SatisfactionParts"/>), with its own topic satisfactions
    /// telling a poor neighbourhood's complaint apart (dirty air, noise,
    /// crime, no school near). Ties go by household id, so the sentence is
    /// the same on every machine and after a reload. Read only, constant work
    /// per card. Unity-free.
    /// </summary>
    public static class Thoughts
    {
        /// <summary>A topic is worth this many satisfaction points at its extreme (0 or 10 000), at a typical weight.</summary>
        public const int TopicPoints = 10;

        /// <summary>A thought in the player's language: the counted form when it counts something, else the template with its values.</summary>
        public static string Say(in Thought t) =>
            t.EnglishPlural != null ? Translations.N(t.Count, t.English, t.EnglishPlural) : Translations.T(t.English, t.Args);

        /// <summary>
        /// The monthly citizen feed's quote (#680), in the player's language:
        /// "The Silva household: “The air here is dirty.”", by the family name
        /// <paramref name="familyName"/> gives for the household quoted (blank:
        /// "A resident"). Null when nobody votes here.
        /// </summary>
        public static string CitizenQuoteText(Electorate electorate, bool complaint, Func<uint, string> familyName)
        {
            if (!CitizenQuote(electorate, complaint, out int id, out Thought thought)) return null;
            string name = familyName?.Invoke((uint)id);
            return string.IsNullOrWhiteSpace(name)
                // TRANSLATORS: A message to the player in the thoughts. {0} is the say
                ? Translations.T("A resident: “{0}”", Say(thought))
                // TRANSLATORS: A message to the player in the thoughts. {0} is a name; {1} is the say
                : Translations.T("The {0} household: “{1}”", name, Say(thought));
        }

        /// <summary>A household's sentence.</summary>
        public static Thought ForHousehold(in ThoughtInputs input)
        {
            var candidates = new List<Thought>(12);
            Candidates(input, candidates);
            return Pick(candidates, input.HouseholdId);
        }

        /// <summary>Every sentence the household could say, with its weight; the heaviest is its thought.</summary>
        public static void Candidates(in ThoughtInputs input, List<Thought> into)
        {
            SatisfactionParts p = input.Parts;
            if (p.Homeless)
            {
                int weight = p.HomelessScore - SatisfactionParts.Neutral;
                into.Add(input.OnNotice
                    ? new Thought(Translations.Mark("We were evicted, and we are still looking for a home here."), ThoughtCause.Homeless, weight)
                    : input.Sheltered
                        ? new Thought(Translations.Mark("We sleep in a shelter: no home here is cheap enough."), ThoughtCause.Homeless, weight)
                        : new Thought(Translations.Mark("We sleep rough: no home here is cheap enough."), ThoughtCause.Homeless, weight));
                if (input.Seeking > 0)
                {
                    // TRANSLATORS: A name or label in the thoughts. {0} is a value
                    into.Add(new Thought(Translations.Mark("One of us is still looking for work."), Translations.Mark("{0} of us are still looking for work."),
                        input.Seeking, ThoughtCause.Jobs, -Math.Min(20, 10 * input.Seeking)));
                }

                return;
            }

            // Work.
            if (input.Seeking > 0 && p.Jobs < 0)
            {
                into.Add(input.Members == 1
                    ? new Thought(Translations.Mark("I can't find work."), ThoughtCause.Jobs, p.Jobs)
                    // TRANSLATORS: A name or label in the thoughts. {0} is a value
                    : new Thought(Translations.Mark("One of us is still looking for work."), Translations.Mark("{0} of us are still looking for work."), input.Seeking, ThoughtCause.Jobs, p.Jobs));
            }
            else if (input.Seeking > 0)
            {
                into.Add(new Thought(Translations.Mark("Most of us have work; one is still looking."), ThoughtCause.Jobs, p.Jobs));
            }
            else if (p.Jobs > 0)
            {
                into.Add(input.Members == 1
                    ? new Thought(Translations.Mark("I have a steady job here."), ThoughtCause.Jobs, p.Jobs)
                    : new Thought(Translations.Mark("We all have work."), ThoughtCause.Jobs, p.Jobs));
            }

            // Money.
            if (p.Rent == -25) into.Add(new Thought(Translations.Mark("We have no income, and the rent is still due."), ThoughtCause.Rent, p.Rent));
            else if (p.Rent < 0) into.Add(new Thought(Translations.Mark("We can't keep up with the rent."), ThoughtCause.Rent, p.Rent));
            else if (p.Rent > 0) into.Add(new Thought(Translations.Mark("The rent is easy on us."), ThoughtCause.Rent, p.Rent));
            if (p.Debt < 0) into.Add(new Thought(Translations.Mark("We are in debt, and it keeps us up at night."), ThoughtCause.Debt, p.Debt));

            // The place: its own reason when the household's topics tell one.
            if (p.Quality != 0) into.Add(QualityThought(p.Quality, input.TopicSatisfaction));

            // Getting about.
            if (input.TripGaveUp) into.Add(new Thought(Translations.Mark("The trip took so long that we gave up."), ThoughtCause.Trip, -8));
            else if (input.CruisedForParking) into.Add(new Thought(Translations.Mark("We drove round and round looking for a parking space."), ThoughtCause.Trip, -4));
            if (p.Commute < 0)
            {
                into.Add(input.CommuteMinutes >= 120
                    ? new Thought(Translations.Mark("Two hours to get to work: it eats our days."), ThoughtCause.Commute, p.Commute)
                    // TRANSLATORS: A name or label in the thoughts. {0} is a value
                    : new Thought(Translations.Mark("Getting to work takes {0} minutes each way."), ThoughtCause.Commute, p.Commute, input.CommuteMinutes));
            }

            if (p.Health < 0) into.Add(new Thought(Translations.Mark("Our health is poor, and it worries us."), ThoughtCause.Health, p.Health));
            if (p.Worship < 0) into.Add(new Thought(Translations.Mark("There is no place of worship near us."), ThoughtCause.Worship, p.Worship));
            else if (p.Worship > 0) into.Add(new Thought(Translations.Mark("We are glad of our place of worship nearby."), ThoughtCause.Worship, p.Worship));

            // What the score does not count, but the household feels: taxes, and a quick commute.
            int[] topics = input.TopicSatisfaction;
            if (topics != null && topics.Length >= Topics.Count)
            {
                int taxes = TopicWeight(topics[(int)Topic.Taxes]);
                if (taxes <= -TopicPoints / 2) into.Add(new Thought(Translations.Mark("Local taxes take too much of what we earn."), ThoughtCause.Topic, taxes));
                int commute = TopicWeight(topics[(int)Topic.Commute]);
                if (p.Commute == 0 && commute >= TopicPoints / 2) into.Add(new Thought(Translations.Mark("Getting about is quick and easy here."), ThoughtCause.Topic, commute));
            }
        }

        /// <summary>The quality of life's sentence, named by the household's worst (or best) neighbourhood topic where one stands out.</summary>
        static Thought QualityThought(int points, int[] topics)
        {
            Topic[] place = { Topic.Pollution, Topic.Noise, Topic.Safety, Topic.Services };
            if (topics != null && topics.Length >= Topics.Count)
            {
                Topic pick = place[0];
                foreach (Topic t in place)
                {
                    int s = topics[(int)t], best = topics[(int)pick];
                    if (points < 0 ? s < best : s > best) pick = t;
                }

                int sat = topics[(int)pick];
                if (points < 0 && sat < 4_000)
                {
                    switch (pick)
                    {
                        case Topic.Pollution: return new Thought(Translations.Mark("The air here is dirty."), ThoughtCause.Quality, points);
                        case Topic.Noise: return new Thought(Translations.Mark("The noise never stops around here."), ThoughtCause.Quality, points);
                        case Topic.Safety: return new Thought(Translations.Mark("We don't feel safe in our street."), ThoughtCause.Quality, points);
                        default: return new Thought(Translations.Mark("There is no school or clinic near us."), ThoughtCause.Quality, points);
                    }
                }

                if (points > 0 && sat > 7_000)
                {
                    switch (pick)
                    {
                        case Topic.Pollution: return new Thought(Translations.Mark("We like it here: the air is clean."), ThoughtCause.Quality, points);
                        case Topic.Noise: return new Thought(Translations.Mark("We like it here: the street is quiet."), ThoughtCause.Quality, points);
                        case Topic.Safety: return new Thought(Translations.Mark("We like it here: we feel safe."), ThoughtCause.Quality, points);
                        default: return new Thought(Translations.Mark("We like it here: the school is close."), ThoughtCause.Quality, points);
                    }
                }
            }

            return points < 0
                ? new Thought(Translations.Mark("Life around here gets us down."), ThoughtCause.Quality, points)
                : new Thought(Translations.Mark("We like it here: it is a good neighbourhood."), ThoughtCause.Quality, points);
        }

        /// <summary>A topic's satisfaction (0 to 10 000, 5 000 neutral) in satisfaction points, ±<see cref="TopicPoints"/>.</summary>
        public static int TopicWeight(int satisfactionBp) => (satisfactionBp - 5_000) * TopicPoints / 5_000;

        /// <summary>
        /// The heaviest of the candidates either way; among equals, the one the
        /// household id picks, so the choice is the same everywhere. "Life here
        /// is fine" when there is none.
        /// </summary>
        public static Thought Pick(List<Thought> candidates, uint householdId)
        {
            if (candidates.Count == 0) return Content();
            int heaviest = 0;
            foreach (Thought t in candidates) heaviest = Math.Max(heaviest, Math.Abs(t.Weight));
            if (heaviest == 0) return Content();
            var tied = new List<Thought>(2);
            foreach (Thought t in candidates)
            {
                if (Math.Abs(t.Weight) == heaviest) tied.Add(t);
            }

            return tied[(int)(householdId % (uint)tied.Count)];
        }

        static Thought Content() => new Thought(Translations.Mark("Life here is fine."), ThoughtCause.Nothing, 0);

        /// <summary>
        /// A person's own sentence when one stands out from the household's
        /// (a pupil with no school place, a long search for work, poor health),
        /// else null: the card then shows the household's.
        /// </summary>
        public static Thought? ForPerson(bool pupilWithoutSchool, bool seekingWork, int monthsSeeking, int health)
        {
            if (pupilWithoutSchool) return new Thought(Translations.Mark("There is no place for me at a school."), ThoughtCause.School, -10);
            if (seekingWork && monthsSeeking >= 3)
            {
                // TRANSLATORS: A name or label in the thoughts. {0} is a value
                return new Thought(Translations.Mark("I have been looking for work for a month."), Translations.Mark("I have been looking for work for {0} months."),
                    monthsSeeking, ThoughtCause.Jobs, -Math.Min(25, 5 + monthsSeeking));
            }

            if (health < 40) return new Thought(Translations.Mark("My health is poor."), ThoughtCause.Health, -10);
            return null;
        }

        /// <summary>
        /// The resident the monthly citizen feed quotes (#680): for a complaint,
        /// the household least satisfied with the town's worst topic; for
        /// praise, the most satisfied with its best (as <c>PoliticsWorld</c>
        /// picks the topic). Ties go to the lower id. Returns false when nobody
        /// votes here.
        /// </summary>
        public static bool CitizenQuote(Electorate electorate, bool complaint, out int householdId, out Thought thought)
        {
            householdId = -1;
            thought = default;
            if (electorate == null || electorate.Electors == 0 || electorate.Opinions.Count == 0) return false;
            int topic = 0;
            for (int t = 1; t < Topics.Count; t++)
            {
                int s = electorate.TopicSatisfaction[t], at = electorate.TopicSatisfaction[topic];
                if (complaint ? s < at : s > at) topic = t;
            }

            HouseholdOpinion chosen = null;
            foreach (HouseholdOpinion o in electorate.Opinions)
            {
                if (chosen == null) chosen = o;
                else
                {
                    int s = o.Satisfaction[topic], at = chosen.Satisfaction[topic];
                    if (complaint ? s < at : s > at) chosen = o;
                    else if (s == at && o.Id < chosen.Id) chosen = o;
                }
            }

            householdId = chosen.Id;
            thought = TopicThought((Topic)topic, complaint);
            return true;
        }

        /// <summary>A topic's sentence in a resident's voice, a complaint or praise.</summary>
        public static Thought TopicThought(Topic topic, bool complaint)
        {
            int w = complaint ? -TopicPoints : TopicPoints;
            switch (topic)
            {
                case Topic.Commute:
                    return complaint ? new Thought(Translations.Mark("The bus never comes, and the roads are jammed."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("Getting about is quick and easy here."), ThoughtCause.Topic, w);
                case Topic.Housing:
                    return complaint ? new Thought(Translations.Mark("We can't keep up with the rent."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("The rent is easy on us."), ThoughtCause.Topic, w);
                case Topic.Services:
                    return complaint ? new Thought(Translations.Mark("There is no school or clinic near us."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("We like it here: the school is close."), ThoughtCause.Topic, w);
                case Topic.Pollution:
                    return complaint ? new Thought(Translations.Mark("The air here is dirty."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("We like it here: the air is clean."), ThoughtCause.Topic, w);
                case Topic.Noise:
                    return complaint ? new Thought(Translations.Mark("The noise never stops around here."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("We like it here: the street is quiet."), ThoughtCause.Topic, w);
                case Topic.Safety:
                    return complaint ? new Thought(Translations.Mark("We don't feel safe in our street."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("We like it here: we feel safe."), ThoughtCause.Topic, w);
                case Topic.Jobs:
                    return complaint ? new Thought(Translations.Mark("There is no work to be had."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("Work is easy to find here."), ThoughtCause.Topic, w);
                default:
                    return complaint ? new Thought(Translations.Mark("Local taxes take too much of what we earn."), ThoughtCause.Topic, w)
                        : new Thought(Translations.Mark("Local taxes are fair here."), ThoughtCause.Topic, w);
            }
        }
    }
}
