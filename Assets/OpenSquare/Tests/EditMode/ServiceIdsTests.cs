using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Achievements;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Rulesets, career tables and scenarios name services by their category id, and the old names of schools and
    /// universities still read as those (issue #1583, <see cref="ServiceIds"/>). Reads the shipped files as text, so it
    /// needs no Lua; <c>RulesetTests</c> loads them as the game does.
    /// </summary>
    public class ServiceIdsTests
    {
        /// <summary>Services a ruleset names that are no category of buildings: the game reads their owner by name.</summary>
        static readonly string[] NotCategories = { "social_housing", "civil_protection" };

        static string PackagesFolder()
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            throw new DirectoryNotFoundException("Assets/StreamingAssets/Packages");
        }

        static IEnumerable<string> Files(string kind, string pattern) =>
            Directory.GetDirectories(PackagesFolder()).Select(p => Path.Combine(p, kind)).Where(Directory.Exists).SelectMany(p => Directory.GetFiles(p, pattern));

        /// <summary>A Lua file without its comments (no text of these files holds two dashes).</summary>
        static string Lua(string path) => Regex.Replace(File.ReadAllText(path), "--[^\n]*", string.Empty);

        static HashSet<string> Categories()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in Files("services", "*.lua"))
            {
                Match block = Regex.Match(Lua(path), @"categories = \{(.*?)\n  \}", RegexOptions.Singleline);
                if (!block.Success) continue;
                foreach (Match m in Regex.Matches(block.Groups[1].Value, @"\bid = ""([^""]+)""")) ids.Add(m.Groups[1].Value);
            }

            return ids;
        }

        [Test]
        public void EveryServiceAShippedRulesetNamesIsACategoryOrAKnownException()
        {
            HashSet<string> categories = Categories();
            Assert.That(categories, Is.SupersetOf(new[] { "police", "education.primary", "education.secondary", "education.higher", "courts" }), "the files are read");
            int rulesets = 0;
            foreach (string path in Files("rulesets", "*.lua"))
            {
                Match block = Regex.Match(Lua(path), @"\n  services = \{(.*?)\n  \},", RegexOptions.Singleline);
                Assert.That(block.Success, Is.True, path);
                string entries = Regex.Replace(block.Groups[1].Value, @"\{[^{}]*\}", "{}");
                List<string> ids = Regex.Matches(entries, @"(?:\[""([^""]+)""\]|([a-z_]+))\s*=").Cast<Match>()
                    .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToList();
                Assert.That(ids, Has.Member("education.primary"), path);
                Assert.That(ids.Where(id => !categories.Contains(id) && !NotCategories.Contains(id)), Is.Empty, path + ": no such service, so its owner would never apply");
                rulesets++;
            }

            Assert.That(rulesets, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void EveryServiceACareerStepOrAShippedScenarioOpensIsACategory()
        {
            HashSet<string> categories = Categories();
            var named = CareerMilestones.Default.SelectMany(m => m.Features).ToList();
            foreach (string path in Files("career", "*.toml")) named.AddRange(CareerMilestones.Parse("test", path, File.ReadAllText(path)).SelectMany(m => m.Features));
            // As written: the readers would turn an old name into today's.
            foreach (string path in Files("career", "*.toml").Concat(Files("scenarios", "*.lua")))
            {
                named.AddRange(Regex.Matches(File.ReadAllText(path), @"""(service\.[a-z0-9_.-]+)""").Cast<Match>().Select(m => m.Groups[1].Value));
            }

            List<string> services = named.Where(f => f.StartsWith("service.", StringComparison.Ordinal)).Select(f => f.Substring("service.".Length)).ToList();
            Assert.That(services, Has.Member("education.primary").And.Member("education.secondary"));
            Assert.That(services.Where(id => !categories.Contains(id)).Distinct(), Is.Empty, "no such service, so it would never be locked");
        }

        [TestCase("education_primary", "education.primary")]
        [TestCase("education_secondary", "education.secondary")]
        [TestCase("higher_education", "education.higher")]
        [TestCase("service.education_primary", "service.education.primary")]
        [TestCase("services.higher_education", "services.education.higher")]
        public void AnOldNameReadsAsTodays(string old, string now)
        {
            Assert.That(ServiceIds.Canonical(old), Is.EqualTo(now));
            Assert.That(ServiceIds.Canonical(now), Is.EqualTo(now));
            Assert.That(ServiceIds.IsOldName(old), Is.True);
            Assert.That(ServiceIds.IsOldName(now), Is.False);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("police")]
        [TestCase("service.")]
        [TestCase("service.police")]
        [TestCase("my.education_primary")]
        [TestCase("education_primary_school")]
        [TestCase("zone.education_primary")]
        public void AnyOtherIdStaysAsItIs(string id)
        {
            Assert.That(ServiceIds.Canonical(id), Is.EqualTo(id));
            Assert.That(ServiceIds.IsOldName(id), Is.False);
        }

        [Test]
        public void OnlySchoolsAndUniversitiesHadAnOldName()
        {
            Assert.That(ServiceIds.HadOldName("education.higher"), Is.True);
            Assert.That(ServiceIds.HadOldName("education.daycare"), Is.False);
            Assert.That(ServiceIds.HadOldName("health"), Is.False);
            Assert.That(ServiceIds.HadOldName(null), Is.False);
        }

        [Test]
        public void ACareerTableWithTheOldNamesOpensTheSchools()
        {
            const string toml = "[a]\nname = \"A\"\npopulation = 10\nfeatures = [\"service.education_primary\", \"service.education.primary\", \"service.fire\"]\n"
                                + "[b]\nname = \"B\"\npopulation = 20\nfeatures = [\"service.education_secondary\"]\n";
            List<CareerMilestone> steps = CareerMilestones.Parse("test", "career.toml", toml);
            Assert.That(steps[0].Features, Is.EqualTo(new[] { "service.education.primary", "service.fire" }), "both names are one feature");
            Assert.That(steps[1].Features, Is.EqualTo(new[] { "service.education.secondary" }));
            Assert.That(CareerMilestones.PopulationFor("service.education.primary"), Is.EqualTo(1_000), "the shipped table");
            Assert.That(CareerMilestones.PopulationFor("service.education_primary"), Is.EqualTo(1_000), "asked by its old name");
        }

        [Test]
        public void AnAchievementThatUnlocksAnOldNameGatesTheService()
        {
            Assert.That(ContentUnlock.Parse("feature:service.higher_education"), Is.EqualTo(ContentUnlock.Feature("service.education.higher")));
        }

        [Test]
        public void ASavedScenarioDraftReadsWithTodaysNames()
        {
            var draft = new ScenarioDraft { Id = "x", Name = "X", RulesetId = "core.rules/default" };
            draft.Unlocks.Add(new ScenarioDraftUnlock { Feature = "service.education_primary", Condition = { Stats = "population >= 100" } });
            draft.Unlocks.Add(new ScenarioDraftUnlock { Feature = "service.fire", Condition = { After = { "service.education_primary" } } });
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) draft.Write(w);
            stream.Position = 0;
            using var r = new BinaryReader(stream);
            ScenarioDraft read = ScenarioDraft.Read(r, ScenarioDraft.SaveVersion);
            Assert.That(read.Unlocks[0].Feature, Is.EqualTo("service.education.primary"));
            Assert.That(read.Unlocks[1].Condition.After, Is.EqualTo(new[] { "service.education.primary" }));
        }

        [Test]
        public void GodModeFindsASchoolByItsOldName()
        {
            ServiceOwnership before = ServiceOwnership.Current;
            try
            {
                ServiceOwnership.Current = new ServiceOwnership();
                ServiceOwnership.Current.Set("education.higher", ServiceOwner.State);
                Assert.That(NationalAssets.TryParse("services.higher_education", out string key, out NationalAssetGroup group, out _), Is.True);
                Assert.That(key, Is.EqualTo("services.education.higher"));
                Assert.That(group, Is.EqualTo(NationalAssetGroup.Services));
            }
            finally
            {
                ServiceOwnership.Current = before;
            }
        }
    }
}
