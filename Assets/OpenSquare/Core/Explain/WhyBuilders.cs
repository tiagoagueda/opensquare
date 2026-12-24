using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Core.Explain
{
    /// <summary>
    /// The why cards' figures in their parts (issue #664): satisfaction,
    /// approval, demand, land value and a firm's profit, each from the split
    /// of the formula the simulation runs. Icons are <c>IconKind</c> names,
    /// doors are HUD tool or lens ids. Read only. Unity-free.
    /// </summary>
    public static class WhyBuilders
    {
        // ---------- Satisfaction ----------

        /// <summary>A household's satisfaction: the neutral 50 and its seven parts, the score clamped to 0 to 100.</summary>
        public static WhyParts Satisfaction(in SatisfactionParts p)
        {
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            var why = new WhyParts(Translations.Mark("Satisfaction"), WhyUnit.Points)
            {
                Start = SatisfactionParts.Neutral,
                Total = p.Score,
                NoteEnglish = Translations.Mark("Every household starts at 50. Below 50 it thinks of leaving the city."),
            };
            if (p.Homeless)
            {
                why.AddPart("Home", Translations.Mark("No home: a shelter or the street"), p.HomelessScore - SatisfactionParts.Neutral, "zoning");
                return why;
            }

            return why
                .AddPart("Work", Translations.Mark("Work, or looking for it"), p.Jobs, "economy.economy")
                .AddPart("Home", Translations.Mark("Rent against income"), p.Rent, "zoning")
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Savings", Translations.Mark("Debt"), p.Debt)
                .AddPart("Environment", Translations.Mark("Quality of life where they live"), p.Quality, "wellbeing")
                .AddPart("Traffic", Translations.Mark("Commute over 45 minutes"), p.Commute, "traffic")
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Health", Translations.Mark("Health"), p.Health, "services")
                .AddPart("Religious", Translations.Mark("A place of worship nearby"), p.Worship, "services");
        }

        // ---------- Approval ----------

        static PoliticsWorld s_ApprovalWorld;
        static long s_ApprovalDay = long.MinValue;
        static WhyParts s_Approval;

        /// <summary>Forgets the cached approval parts (a new game, a load).</summary>
        public static void Reset()
        {
            s_ApprovalWorld = null;
            s_ApprovalDay = long.MinValue;
            s_Approval = null;
        }

        /// <summary>
        /// Approval of the mayor: the mean over electors of what each
        /// household's approval adds to undecided (<see cref="Electorate.ApprovalOf"/>),
        /// mood split by its eight topics. One walk over the electorate, kept
        /// until the next game day. Null when nobody votes.
        /// </summary>
        public static WhyParts Approval(PoliticsWorld world)
        {
            if (world == null || world.Electorate.Electors == 0) return null;
            if (ReferenceEquals(world, s_ApprovalWorld) && world.Day == s_ApprovalDay && s_Approval != null) return s_Approval;
            s_Approval = ApprovalNow(world);
            s_ApprovalWorld = world;
            s_ApprovalDay = world.Day;
            return s_Approval;
        }

        /// <summary><see cref="Approval"/> without the cache.</summary>
        public static WhyParts ApprovalNow(PoliticsWorld world)
        {
            Electorate electorate = world.Electorate;
            long total = 0, trust = 0, closeness = 0, news = 0, local = 0, groups = 0;
            var moodByTopic = new double[Topics.Count];
            for (int i = 0; i < electorate.Opinions.Count; i++)
            {
                HouseholdOpinion o = electorate.Opinions[i];
                VoterHousehold v = electorate.Voters[i];
                int e = Math.Max(0, v.Electors);
                if (e == 0) continue;
                ApprovalParts a = Electorate.ApprovalOf(o, v, world);
                total += e;
                trust += (long)a.Trust * e;
                closeness += (long)a.Closeness * e;
                news += (long)a.News * e;
                local += (long)a.Local * e;
                groups += (long)a.Groups * e;
                double[] split = MoodByTopic(o, a.Mood);
                for (int t = 0; t < Topics.Count; t++) moodByTopic[t] += split[t] * e;
            }

            var why = new WhyParts(Translations.Mark("Approval of the mayor"), WhyUnit.BasisPoints)
            {
                Start = ApprovalParts.Undecided,
                NoteEnglish = Translations.Mark("The average household's leaning: each starts undecided at 50 %, and those above it approve. The figure on the bar is the share who approve."),
            };
            if (total == 0) return why;
            for (int t = 0; t < Topics.Count; t++)
            {
                why.AddPart(TopicIcon((Topic)t), TopicName((Topic)t), moodByTopic[t] / total, TopicDoor((Topic)t));
            }

            return why
                .AddPart("Trust", Translations.Mark("Trust in the mayor's party"), trust / (double)total, "politics.panel")
                .AddPart("Party", Translations.Mark("How close they stand to the mayor's party"), closeness / (double)total, "politics.panel")
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Megaphone", Translations.Mark("The news"), news / (double)total, "politics.panel")
                .AddPart("Proposal", Translations.Mark("Projects near their homes"), local / (double)total, "politics.panel")
                // TRANSLATORS: A part of the mayor's approval: what residents' associations, businesses and environmental groups feel. Short text: keep the translation short too
                .AddPart("Handshake", Translations.Mark("Interest groups"), groups / (double)total, "politics.panel");
        }

        /// <summary>
        /// A household's mood part split by topic: each topic's satisfaction
        /// against the 6 000 a typical household feels, by its weight, scaled
        /// so the topics add up to the part exactly.
        /// </summary>
        public static double[] MoodByTopic(HouseholdOpinion o, int moodPart)
        {
            var split = new double[Topics.Count];
            long weights = 0;
            for (int t = 0; t < Topics.Count; t++) weights += o.Weight[t];
            double sum = 0;
            int largest = 0;
            for (int t = 0; t < Topics.Count; t++)
            {
                split[t] = weights == 0 ? 0 : (o.Satisfaction[t] - 6_000.0) * o.Weight[t] / weights * 3 / 2;
                sum += split[t];
                if (Math.Abs(split[t]) > Math.Abs(split[largest])) largest = t;
            }

            // Whole-number rounding in the mood leaves a point or two: give it to the largest topic.
            split[largest] += moodPart - sum;
            return split;
        }

        public static string TopicName(Topic t) => t switch
        {
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            Topic.Commute => Translations.Mark("Getting about"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            Topic.Housing => Translations.Mark("Housing costs"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            Topic.Services => Translations.Mark("Services nearby"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            Topic.Pollution => Translations.Mark("Clean air"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            Topic.Noise => Translations.Mark("Quiet"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            Topic.Safety => Translations.Mark("Safety"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            Topic.Jobs => Translations.Mark("Jobs"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            _ => Translations.Mark("Local taxes"),
        };

        public static string TopicIcon(Topic t) => t switch
        {
            Topic.Commute => "Traffic",
            Topic.Housing => "Home",
            Topic.Services => "Hospital",
            Topic.Pollution => "Pollution",
            Topic.Noise => "Sound",
            Topic.Safety => "Warning",
            Topic.Jobs => "Jobs",
            _ => "Tax",
        };

        public static string TopicDoor(Topic t) => t switch
        {
            Topic.Commute => "traffic",
            Topic.Housing => "zoning",
            Topic.Services => "services",
            Topic.Pollution => "pollution",
            Topic.Noise => "noise",
            Topic.Safety => "crime",
            Topic.Jobs => "zoning",
            _ => "economy.budget",
        };

        // ---------- Demand ----------

        /// <summary>One use's demand: what is asked for, less what taxes, empty space and building sites cover. Null when there is no demand to explain.</summary>
        public static WhyParts Demand(DevelopmentDemand demand, int use)
        {
            if (demand == null || demand.Unconstrained || use < 0 || use >= DevelopmentDemand.UseCount) return null;
            DemandParts p = demand.Parts(use);
            bool homes = use == DevelopmentDemand.Housing;
            var why = new WhyParts(UseTitle(use), homes ? WhyUnit.Count : WhyUnit.SquareMetres)
            {
                Total = demand.Shortfall[use],
                NoteEnglish = homes
                    ? Translations.Mark("Homes still wanted: those who would move in, the homeless and a few empty homes for moves, less the homes empty or being built.")
                    : Translations.Mark("Space still wanted: what firms looked for and did not find, and room to employ job seekers, less the premises empty or being built."),
            };
            if (homes) why.AddPart("Arrivals", Translations.Mark("Households who would move in"), p.Asked, "statistics");
            else why.AddPart("Briefcase", Translations.Mark("Space firms looked for and did not find"), p.Asked, "economy.economy");
            return why
                .AddPart("JobSeeking", Translations.Mark("Room to employ job seekers"), p.JobSeekers, "economy.economy")
                .AddPart("Home", Translations.Mark("Households with no home"), p.Homeless, "zoning")
                .AddPart("Vacant", Translations.Mark("Empty homes kept for moves"), p.EmptyForMoves)
                .AddPart("Tax", Translations.Mark("Taxes against the usual rate"), p.Taxes, "economy.budget")
                .AddPart("Vacant", homes ? Translations.Mark("Homes standing empty") : Translations.Mark("Premises standing empty"), p.Vacant)
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Construction", Translations.Mark("Being built"), p.Building)
                .AddPart("Construction", Translations.Mark("Sites started today"), p.TakenToday);
        }

        static string UseTitle(int use) => use switch
        {
            DevelopmentDemand.Housing => Translations.Mark("Demand for homes"),
            DevelopmentDemand.Shops => Translations.Mark("Demand for shops"),
            DevelopmentDemand.Offices => Translations.Mark("Demand for offices"),
            DevelopmentDemand.Industry => Translations.Mark("Demand for industry"),
            _ => Translations.Mark("Demand for farms"),
        };

        // ---------- Land value ----------

        /// <summary>Land value: an ordinary plot (100 %) and every factor's effect, as <see cref="LandValue.Explain"/> gives them. Null when there is no building land.</summary>
        public static WhyParts LandValueOf(LandValueExplanation e)
        {
            if (e == null || e.Places == 0) return null;
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            var why = new WhyParts(Translations.Mark("Land value"), WhyUnit.Permille)
            {
                Start = 1000,
                Total = e.IndexPermille,
                NoteEnglish = Translations.Mark("Against an ordinary plot, as things stand now. Rents and what developers pay follow it."),
            };
            foreach (LandValueFactor f in e.Factors) why.AddPart(FactorIcon(f.Kind), FactorName(f), f.Permille, FactorDoor(f.Kind));
            return why;
        }

        /// <summary>A land value factor's name in English, marked for translation.</summary>
        public static string FactorName(LandValueFactor factor) => factor.Kind switch
        {
            LandValueFactorKind.Access => factor.Permille >= 0 ? Translations.Mark("Daily needs within a walk") : Translations.Mark("Few daily needs within a walk"),
            LandValueFactorKind.Services => Translations.Mark("Services and leisure nearby"),
            LandValueFactorKind.Parks => Translations.Mark("Parks and nature nearby"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            LandValueFactorKind.Water => Translations.Mark("Water nearby"),
            LandValueFactorKind.View => Translations.Mark("A view from higher ground"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            LandValueFactorKind.Trees => Translations.Mark("Tree cover"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            LandValueFactorKind.Noise => Translations.Mark("Noise"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            LandValueFactorKind.Air => Translations.Mark("Air pollution"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            LandValueFactorKind.Crime => Translations.Mark("Crime"),
            LandValueFactorKind.Sewage => Translations.Mark("Sewage and floods"),
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            LandValueFactorKind.Waste => Translations.Mark("Uncollected waste"),
            LandValueFactorKind.WasteFacility => Translations.Mark("A waste facility nearby"),
            LandValueFactorKind.Hazard => Translations.Mark("A tanker terminal's safety distance"),
            _ => factor.Permille >= 0 ? Translations.Mark("The city is short of space") : Translations.Mark("Space stands empty in the city"),
        };

        static string FactorIcon(LandValueFactorKind kind) => kind switch
        {
            LandValueFactorKind.Access => "Shop",
            LandValueFactorKind.Services => "Hospital",
            LandValueFactorKind.Parks => "Trees",
            LandValueFactorKind.Water => "Water",
            LandValueFactorKind.View => "Mountain",
            LandValueFactorKind.Trees => "Trees",
            LandValueFactorKind.Noise => "Sound",
            LandValueFactorKind.Air => "Pollution",
            LandValueFactorKind.Crime => "Warning",
            LandValueFactorKind.Sewage => "Sewage",
            LandValueFactorKind.Waste => "Remove",
            LandValueFactorKind.WasteFacility => "Factory",
            LandValueFactorKind.Hazard => "Warning",
            _ => "Zoning",
        };

        static string FactorDoor(LandValueFactorKind kind) => kind switch
        {
            LandValueFactorKind.Access => "accessibility",
            LandValueFactorKind.Services => "services",
            LandValueFactorKind.Parks => "trees",
            LandValueFactorKind.Trees => "trees",
            LandValueFactorKind.Noise => "noise",
            LandValueFactorKind.Air => "pollution",
            LandValueFactorKind.Crime => "crime",
            LandValueFactorKind.Sewage => "sewage",
            LandValueFactorKind.Demand => "zoning",
            _ => null,
        };

        // ---------- A firm's profit ----------

        /// <summary>A firm's profit for a month: what came in less what went out, then the causes its card knows, as notes.</summary>
        public static WhyParts Profit(in FirmAccounts a, IReadOnlyList<string> causesEnglish = null)
        {
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            var why = new WhyParts(Translations.Mark("Profit"), WhyUnit.Cents);
            // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
            why.AddPart("Shop", Translations.Mark("Sales"), a.Sales)
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Export", Translations.Mark("Exports"), a.Exports)
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Import", Translations.Mark("Inputs bought"), -a.Inputs)
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Freight", Translations.Mark("Freight"), -a.Freight)
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Work", Translations.Mark("Wages"), -a.Wages)
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Building", Translations.Mark("Rent"), -a.Rent)
                // TRANSLATORS: A name or label in the why builders. Short text: keep the translation short too
                .AddPart("Tax", Translations.Mark("Taxes"), -a.Taxes, "economy.budget");
            if (causesEnglish != null && causesEnglish.Count > 0) why.NoteEnglish = causesEnglish[0];
            return why;
        }
    }
}
