using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Services;

namespace OpenSquare.Core.Setup
{
    /// <summary>One step of a career game (issue #647): the features that open when the town has this many residents.</summary>
    public readonly struct CareerMilestone
    {
        /// <summary>Stable id ("town"): what <c>CareerMilestoneCommand</c> carries, so a mod that reorders the table cannot open the wrong step.</summary>
        public readonly string Id;

        /// <summary>Residents the town needs.</summary>
        public readonly int Population;

        /// <summary>What the step is called, as an English text to translate (<see cref="Translations.Mark(string)"/>).</summary>
        public readonly string Name;

        /// <summary>The feature ids it opens (<c>Core.Rules.Features</c>: "service.police", "transport.bus", "policy.parking").</summary>
        public readonly string[] Features;

        /// <summary>
        /// The one-off grant the state pays when the step is reached, in basis points of the ruleset's starting cash
        /// (10 000 is the whole of it), so it is felt the same in every currency. 0 pays nothing.
        /// </summary>
        public readonly int RewardBp;

        /// <summary>The picture the goal card and the banner show for the step (a picture id), or empty for the generic one.</summary>
        public readonly string Picture;

        public CareerMilestone(string id, int population, string name, int rewardBp, string picture, params string[] features)
        {
            Id = id;
            Population = population;
            Name = name;
            RewardBp = rewardBp;
            Picture = picture ?? string.Empty;
            Features = features;
        }
    }

    /// <summary>
    /// The population milestones of a career game (issue #647): a new town has
    /// roads, zoning, power, water, sewers and rubbish collection; the rest of
    /// the services, the transport modes, the larger networks and the groups of
    /// policies open as it grows. Locked and unlocked with the same feature
    /// mechanism scenarios use (<c>RulesStateAccess.IsUnlocked</c>), so every
    /// tool that honours those honours these. Sandbox and Creative games lock
    /// nothing. The table is data: <c>core.rules/career/career.toml</c> ships
    /// the default, and a package names its own with the <c>career</c> key of
    /// its manifest (<see cref="Load"/>); the table in code below is what is
    /// used before any package is read and when a file is broken.
    /// </summary>
    public static class CareerMilestones
    {
        /// <summary>Longest step id: a <c>FixedString64Bytes</c> in the command, with room to spare.</summary>
        public const int MaxIdLength = 48;

        /// <summary>The ids of the policy groups a career game locks: <c>policy.</c> and a policy's category (docs/RULESETS.md "Features").</summary>
        public const string PolicyGroupPrefix = "policy.";

        static readonly Regex s_Id = new Regex("^[a-z0-9][a-z0-9_-]*$", RegexOptions.CultureInvariant);

        /// <summary>The steps built into the game: the same as <c>core.rules/career/career.toml</c> (a test keeps them equal).</summary>
        public static readonly IReadOnlyList<CareerMilestone> Default = new[]
        {
            new CareerMilestone("village", 300, Translations.Mark("Village"), 100, "", "service.fire", "transport.bus", "service.post", "service.worship", "service.sports", "service.civic"),
            // TRANSLATORS: A name or label in the career milestones. Short text: keep the translation short too
            new CareerMilestone("small-town", 1000, Translations.Mark("Small town"), 200, "", "service.police", "service.health", "service.education.primary", "service.education.daycare", "service.parks"),
            // TRANSLATORS: A name or label in the career milestones. Short text: keep the translation short too
            new CareerMilestone("town", 3000, Translations.Mark("Town"), 300, "", "service.education.secondary", "service.deathcare", "service.hospitals", "service.social_care", "service.civil_protection", "transport.tram", "transport.parking", "transport.cable_car", "policy.traffic", "policy.parking"),
            // TRANSLATORS: A name or label in the career milestones. Short text: keep the translation short too
            new CareerMilestone("large-town", 8000, Translations.Mark("Large town"), 500, "", "service.courts", "service.education.higher", "transport.rail", "utility.gas", "utility.telecom", "utility.heating", "transport.ferry", "policy.taxes", "policy.incentives", "policy.land"),
            new CareerMilestone("city", 20000, Translations.Mark("City"), 800, "", "service.prisons", "tool.terraform", "transport.port", "policy.transport", "policy.general"),
            new CareerMilestone("big-city", 50000, Translations.Mark("Big city"), 1200, "", "transport.metro", "transport.monorail"),
            new CareerMilestone("metropolis", 100000, Translations.Mark("Metropolis"), 2000, "", "transport.airport"),
        };

        static IReadOnlyList<CareerMilestone> s_Current = Default;

        /// <summary>The steps of the game in play, in rising order of residents.</summary>
        public static IReadOnlyList<CareerMilestone> All => s_Current;

        /// <summary>Takes a table for the game in play (a table already checked by <see cref="Parse"/>); null or empty goes back to the built-in one.</summary>
        public static void Use(IReadOnlyList<CareerMilestone> table) => s_Current = table != null && table.Count > 0 ? table : Default;

        /// <summary>Back to the built-in table.</summary>
        public static void Reset() => s_Current = Default;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();

        /// <summary>The step with this id, or null.</summary>
        public static CareerMilestone? Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (CareerMilestone m in All)
            {
                if (string.Equals(m.Id, id, StringComparison.Ordinal)) return m;
            }

            return null;
        }

        /// <summary>Where the step with this id is in the table, or -1.</summary>
        public static int IndexOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Id, id, StringComparison.Ordinal)) return i;
            }

            return -1;
        }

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
        public static int PopulationFor(string featureId) => StepFor(featureId)?.Population ?? 0;

        /// <summary>The step that opens a feature, or null when none does.</summary>
        public static CareerMilestone? StepFor(string featureId)
        {
            featureId = ServiceIds.Canonical(featureId);
            foreach (CareerMilestone m in All)
            {
                if (Array.IndexOf(m.Features, featureId) >= 0) return m;
            }

            return null;
        }

        /// <summary>The grant a step pays, in cents, from the ruleset's starting cash (0 for no reward or no cash).</summary>
        public static long RewardCents(CareerMilestone step, long startingCashCents) =>
            step.RewardBp <= 0 || startingCashCents <= 0 ? 0 : startingCashCents / 10_000 * step.RewardBp;

        /// <summary>The budget line a step's grant is booked under.</summary>
        public static string RewardLine(string id) => "grant:career_" + id;

        /// <summary>The feature a policy's group is locked by, from the policy's category ("parking" gives "policy.parking").</summary>
        public static string PolicyFeature(string category) => PolicyGroupPrefix + (string.IsNullOrEmpty(category) ? "general" : category);

        /// <summary>
        /// Reads a career file: one <c>[table]</c> per step, named by its id, with <c>population</c>, <c>name</c>,
        /// <c>features</c> and optionally <c>reward_bp</c> and <c>picture</c>. The steps come back in rising order of
        /// residents, whatever order the file has them in. Throws <see cref="ModException"/> naming the file and step.
        /// </summary>
        public static List<CareerMilestone> Parse(string packageId, string path, string tomlText)
        {
            Dictionary<string, object> toml;
            try
            {
                toml = TomlLite.Parse(tomlText);
            }
            catch (TomlLite.ParseException e)
            {
                throw new ModException($"{packageId}: {path}: {e.Message}");
            }

            var steps = new List<CareerMilestone>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var featuresSeen = new HashSet<string>(StringComparer.Ordinal);
            var opened = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> entry in toml)
            {
                string where = $"{packageId}: {path}: [{entry.Key}]";
                if (!(entry.Value is Dictionary<string, object> table))
                {
                    throw new ModException($"{where}: a step must be its own [table], such as [village]");
                }

                if (!s_Id.IsMatch(entry.Key) || entry.Key.Length > MaxIdLength)
                {
                    throw new ModException($"{where}: the id must be lower-case letters, digits, '-' and '_', at most {MaxIdLength} long");
                }

                if (!ids.Add(entry.Key)) throw new ModException($"{where}: the id is used twice");
                string name = table.TryGetValue("name", out object n) ? n as string : null;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 80) throw new ModException($"{where}: needs a \"name\" of at most 80 characters");
                if (!table.TryGetValue("population", out object p) || !(p is long population) || population < 1 || population > 100_000_000)
                {
                    throw new ModException($"{where}: needs a \"population\", a whole number of residents from 1 to 100 000 000");
                }

                long reward = 0;
                if (table.TryGetValue("reward_bp", out object r))
                {
                    if (!(r is long rl) || rl < 0 || rl > 100_000) throw new ModException($"{where}: \"reward_bp\" must be a whole number from 0 to 100 000 (10 000 is the ruleset's starting cash)");
                    reward = rl;
                }

                string picture = string.Empty;
                if (table.TryGetValue("picture", out object pic))
                {
                    picture = pic as string ?? throw new ModException($"{where}: \"picture\" must be a string");
                    if (picture.Length > 80) throw new ModException($"{where}: \"picture\" is longer than 80 characters");
                }

                if (!table.TryGetValue("features", out object f) || !(f is List<object> list) || list.Count == 0 || list.Count > 64)
                {
                    throw new ModException($"{where}: needs \"features\", a list of one to 64 feature ids");
                }

                var features = new List<string>();
                foreach (object item in list)
                {
                    if (!(item is string feature) || feature.Length == 0 || feature.Length > 60 || feature.IndexOf('.') < 0)
                    {
                        throw new ModException($"{where}: each feature is an id such as \"service.police\" (at most 60 characters)");
                    }

                    if (!featuresSeen.Add(feature)) throw new ModException($"{where}: \"{feature}\" is opened by two steps");

                    // An old name of a service is the same feature (#1583): a table that lists both names opens it once.
                    string id = ServiceIds.Canonical(feature);
                    if (opened.Add(id)) features.Add(id);
                }

                steps.Add(new CareerMilestone(entry.Key, (int)population, name, (int)reward, picture, features.ToArray()));
            }

            if (steps.Count == 0) throw new ModException($"{packageId}: {path}: has no steps");
            steps.Sort((a, b) => a.Population.CompareTo(b.Population));
            for (int i = 1; i < steps.Count; i++)
            {
                if (steps[i].Population == steps[i - 1].Population)
                {
                    throw new ModException($"{packageId}: {path}: [{steps[i - 1].Id}] and [{steps[i].Id}] both need {steps[i].Population} residents");
                }
            }

            return steps;
        }

        /// <summary>
        /// The table of the packages in load order: the last package that names a <c>career</c> file decides (a region's
        /// ruleset replaces the default, it does not add to it). A missing or broken file is left out and reported; when
        /// none is good the built-in table stays.
        /// </summary>
        public static IReadOnlyList<CareerMilestone> Load(IEnumerable<ModPackage> packages, List<string> errors)
        {
            IReadOnlyList<CareerMilestone> table = Default;
            foreach (ModPackage package in packages)
            {
                foreach (string path in package.Manifest.Career)
                {
                    try
                    {
                        if (!package.Exists(path))
                        {
                            throw new ModException($"{package.Id}: {path} is listed under career but is not in the package");
                        }

                        table = Parse(package.Id, path, package.ReadText(path));
                    }
                    catch (ModException e)
                    {
                        errors?.Add(e.Message);
                    }
                }
            }

            return table;
        }
    }
}
