using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Setup
{
    /// <summary>One step of a career game (issue #647): the features that open when the town has this many residents.</summary>
    public readonly struct CareerMilestone
    {
        /// <summary>Residents the town needs.</summary>
        public readonly int Population;

        /// <summary>What the step is called, as an English text to translate (<see cref="Translations.Mark(string)"/>).</summary>
        public readonly string Name;

        /// <summary>The feature ids it opens (<c>Core.Rules.Features</c>: "service.police", "transport.bus").</summary>
        public readonly string[] Features;

        public CareerMilestone(int population, string name, params string[] features)
        {
            Population = population;
            Name = name;
            Features = features;
        }
    }

    /// <summary>
    /// The population milestones of a career game (issue #647): a new town has
    /// roads, zoning, power, water, sewers and rubbish collection; the rest of
    /// the services, the transport modes and the larger networks open as it
    /// grows. Locked and unlocked with the same feature mechanism scenarios
    /// use (<c>RulesStateAccess.IsUnlocked</c>), so every tool that honours
    /// those honours these. Sandbox and Creative games lock nothing. The
    /// table is plain data in code for now (no ruleset or mod can change it
    /// yet); the numbers are a first guess for play-testing.
    /// </summary>
    public static class CareerMilestones
    {
        public static readonly IReadOnlyList<CareerMilestone> All = new[]
        {
            new CareerMilestone(300, Translations.Mark("Village"), "service.fire", "transport.bus"),
            new CareerMilestone(1000, Translations.Mark("Small town"), "service.police", "service.health", "service.education_primary", "service.parks"),
            new CareerMilestone(3000, Translations.Mark("Town"), "service.education_secondary", "service.deathcare", "transport.tram", "transport.parking", "transport.cable_car"),
            new CareerMilestone(8000, Translations.Mark("Large town"), "transport.rail", "utility.gas", "utility.telecom", "utility.heating", "transport.ferry"),
            new CareerMilestone(20000, Translations.Mark("City"), "tool.terraform", "transport.port"),
            new CareerMilestone(50000, Translations.Mark("Big city"), "transport.metro", "transport.monorail"),
            new CareerMilestone(100000, Translations.Mark("Metropolis"), "transport.airport"),
        };

        /// <summary>Every feature a career game locks at the start, in milestone order.</summary>
        public static List<string> LockedAtStart()
        {
            var features = new List<string>();
            foreach (CareerMilestone m in All) features.AddRange(m.Features);
            return features;
        }

        /// <summary>How many milestones a town of this size has reached (they are in rising order).</summary>
        public static int Reached(long population)
        {
            int n = 0;
            while (n < All.Count && population >= All[n].Population) n++;
            return n;
        }

        /// <summary>The next milestone a town of this size has not reached, or null at the last.</summary>
        public static CareerMilestone? Next(long population)
        {
            int n = Reached(population);
            return n < All.Count ? All[n] : (CareerMilestone?)null;
        }

        /// <summary>The residents needed for a feature, or 0 when no milestone opens it.</summary>
        public static int PopulationFor(string featureId)
        {
            foreach (CareerMilestone m in All)
            {
                if (Array.IndexOf(m.Features, featureId) >= 0) return m.Population;
            }

            return 0;
        }
    }
}
