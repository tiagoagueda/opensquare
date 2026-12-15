using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Naming;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Resident names (issue #758): a household shares its family name, the given name follows the
    /// sex, a culture's order and partner rule are kept, and every name is the same on every machine.
    /// Pure: runs in .NET too.
    /// </summary>
    public class ResidentNamesTests
    {
        const int Head = 0, Partner = 1, Child = 2, Other = 3;

        static string Packages()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string packages = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(packages)) return packages;
                }
            }

            Assert.Fail("the repository's packages were not found");
            return null;
        }

        static CultureNameCatalog Shipped()
        {
            var catalog = new CultureNameCatalog();
            var errors = new List<string>();
            foreach (string file in new[] { "neutral", "portugal", "united-states", "japan" })
            {
                catalog.Add(CultureNameStyle.Parse(file, File.ReadAllText(Path.Combine(Packages(), "core.names", "names", file + ".toml")), errors));
            }

            Assert.That(errors, Is.Empty);
            return catalog;
        }

        static string[] Part(CultureNameCatalog c, string culture, string part) => c.StyleFor(culture).Part(part);

        [TestCase("")]
        [TestCase("pt")]
        [TestCase("us")]
        [TestCase("ja")]
        public void ANameIsTheSameEveryTimeAndOnEveryMachine(string culture)
        {
            CultureNameCatalog a = Shipped(), b = Shipped();
            for (uint h = 1; h < 100; h++)
            {
                Assert.That(ResidentNameBook.Household(a, culture, 9, h), Is.Not.Empty);
                Assert.That(ResidentNameBook.Household(b, culture, 9, h), Is.EqualTo(ResidentNameBook.Household(a, culture, 9, h)));
                string name = ResidentNameBook.Person(a, culture, 9, h, h * 10, true, Head);
                Assert.That(name, Is.Not.Empty);
                Assert.That(ResidentNameBook.Person(b, culture, 9, h, h * 10, true, Head), Is.EqualTo(name));
                Assert.That(name.Length, Is.LessThanOrEqualTo(CityNameCatalog.MaxChars));
                Assert.That(ResidentNameBook.Firm(b, culture, 9, (int)h, "bakery"), Is.EqualTo(ResidentNameBook.Firm(a, culture, 9, (int)h, "bakery")));
                Assert.That(ResidentNameBook.Firm(a, culture, 9, (int)h, "bakery"), Is.Not.Empty);
            }
        }

        [Test]
        public void ADifferentWorldSeedGivesDifferentNames()
        {
            CultureNameCatalog c = Shipped();
            int different = 0;
            for (uint h = 1; h < 50; h++)
            {
                if (ResidentNameBook.Household(c, "pt", 1, h) != ResidentNameBook.Household(c, "pt", 2, h)) different++;
            }

            Assert.That(different, Is.GreaterThan(25));
        }

        [Test]
        public void ChildrenAndTheHeadShareTheHouseholdsFamilyName()
        {
            CultureNameCatalog c = Shipped();
            for (uint h = 1; h < 60; h++)
            {
                string family = ResidentNameBook.Household(c, "us", 4, h);
                foreach (int role in new[] { Head, Child, Partner })
                {
                    Assert.That(ResidentNameBook.Person(c, "us", 4, h, 100 + (ulong)role + h * 7, false, role), Does.EndWith(" " + family));
                }
            }
        }

        [Test]
        public void ThePersonRuleOfACultureOrdersTheName()
        {
            CultureNameCatalog c = Shipped();
            string[] families = Part(c, "ja", "family");
            for (uint h = 1; h < 40; h++)
            {
                string name = ResidentNameBook.Person(c, "ja", 3, h, h, true, Head);
                Assert.That(families, Has.Member(name.Split(' ')[0]), "family name first: " + name);
                Assert.That(name.Split(' ')[0], Is.EqualTo(ResidentNameBook.Household(c, "ja", 3, h)));
            }
        }

        [Test]
        public void TheGivenNameFollowsTheSex()
        {
            CultureNameCatalog c = Shipped();
            string[] men = Part(c, "pt", "given_m"), women = Part(c, "pt", "given_f");
            for (ulong p = 1; p < 80; p++)
            {
                Assert.That(men, Has.Member(ResidentNameBook.Person(c, "pt", 5, 1, p, false, Child).Split(' ')[0]));
                Assert.That(women, Has.Member(ResidentNameBook.Person(c, "pt", 5, 1, p, true, Child).Split(' ')[0]));
            }
        }

        [Test]
        public void ASpouseKeepsTheirOwnNameOnlyWhereTheCultureSaysSo()
        {
            CultureNameCatalog c = Shipped();
            // Portugal keeps names; the United States does not.
            int apart = 0;
            for (uint h = 1; h < 60; h++)
            {
                string headFamily = ResidentNameBook.Person(c, "pt", 5, h, h * 2, false, Head).Split(' ')[1];
                string partnerFamily = ResidentNameBook.Person(c, "pt", 5, h, h * 2 + 1, true, Partner).Split(' ')[1];
                if (headFamily != partnerFamily) apart++;
                Assert.That(ResidentNameBook.Person(c, "us", 5, h, h * 2 + 1, true, Partner), Does.EndWith(" " + ResidentNameBook.Household(c, "us", 5, h)));
            }

            Assert.That(apart, Is.GreaterThan(30));
        }

        [Test]
        public void ALodgerHasTheirOwnFamilyNameWhicheverHouseholdAsks()
        {
            CultureNameCatalog c = Shipped();
            int same = 0;
            for (uint h = 1; h < 60; h++)
            {
                if (ResidentNameBook.Person(c, "us", 6, h, 5000 + h, false, Other).EndsWith(" " + ResidentNameBook.Household(c, "us", 6, h))) same++;
            }

            Assert.That(same, Is.LessThan(20), "drawn from the person, not the household");
            Assert.That(ResidentNameBook.Person(c, "us", 6, 1, 77, false, Other), Is.EqualTo(ResidentNameBook.Person(c, "us", 6, 1, 77, false, Other)));
        }

        [Test]
        public void OnlyTheKitsCultureIsUsed()
        {
            CultureNameCatalog c = Shipped();
            string[] japanese = Part(c, "ja", "family");
            string[] portuguese = Part(c, "pt", "family");
            for (uint h = 1; h < 100; h++)
            {
                Assert.That(japanese, Has.Member(ResidentNameBook.Household(c, "ja", 8, h)));
                Assert.That(portuguese, Has.Member(ResidentNameBook.Household(c, "pt", 8, h)));
            }

            // No culture for the code: the neutral names, never another culture's.
            string[] neutral = Part(c, "", "family");
            Assert.That(neutral, Has.Member(ResidentNameBook.Household(c, "xx", 8, 1)));
        }

        [Test]
        public void ACultureWithoutAPersonOrderKeepsItsPersonPatterns()
        {
            var c = new CultureNameCatalog();
            var errors = new List<string>();
            c.Add(CultureNameStyle.Parse("old", "culture = \"zz\"\n[patterns]\nperson = [\"{a}\"]\n[parts]\na = [\"Zed\"]\n", errors));
            Assert.That(errors, Is.Empty);
            Assert.That(ResidentNameBook.Person(c, "zz", 1, 1, 1, true, Head), Is.EqualTo("Zed"));
            Assert.That(ResidentNameBook.Household(c, "zz", 1, 1), Is.EqualTo("Zed"));
        }

        [Test]
        public void NoNamesLoadedGivesNothing()
        {
            var c = new CultureNameCatalog();
            Assert.That(ResidentNameBook.Household(c, "pt", 1, 1), Is.Empty);
            Assert.That(ResidentNameBook.Person(c, "pt", 1, 1, 1, true, Head), Is.Empty);
            Assert.That(ResidentNameBook.Firm(c, "pt", 1, 1, "x"), Is.Empty);
            Assert.That(ResidentNameBook.Firm(null, "pt", 1, 1, "x"), Is.Empty);
        }

        [Test]
        public void NamesRepeatForPeopleButFirmsMostlyDoNot()
        {
            CultureNameCatalog c = Shipped();
            var firms = new HashSet<string>();
            for (int f = 1; f <= 200; f++) firms.Add(ResidentNameBook.Firm(c, "pt", 2, f, "bakery"));
            Assert.That(firms.Count, Is.GreaterThan(150));
        }

        [TestCase("person_order = [\"{given} {nope}\"]\n[patterns]\nperson = [\"{given}\"]\n[parts]\ngiven = [\"A\"]\nfamily = [\"B\"]\n", "nope")]
        [TestCase("person_order = [\"{family}\"]\n[patterns]\nperson = [\"{given}\"]\n[parts]\ngiven = [\"A\"]\nfamily = [\"B\"]\n", "{given}")]
        [TestCase("person_order = [\"{given} {family}\"]\n[patterns]\nperson = [\"{given}\"]\n[parts]\ngiven = [\"A\"]\n", "family")]
        [TestCase("person_order = [\"{given} {family}\"]\n[patterns]\nperson = [\"{family}\"]\n[parts]\nfamily = [\"A\"]\n", "given")]
        [TestCase("person_order = []\n[patterns]\nperson = [\"{given}\"]\n[parts]\ngiven = [\"A\"]\nfamily = [\"B\"]\n", "person_order")]
        [TestCase("person_order = [\"{given} {family\"]\n[patterns]\nperson = [\"{given}\"]\n[parts]\ngiven = [\"A\"]\nfamily = [\"B\"]\n", "unclosed")]
        [TestCase("spouses_keep_names = \"yes\"\n[patterns]\nperson = [\"{given}\"]\n[parts]\ngiven = [\"A\"]\n", "spouses_keep_names")]
        public void AFileWithAnUnsoundPersonOrderIsRefusedWithItsReason(string text, string reason)
        {
            var errors = new List<string>();
            Assert.That(CultureNameStyle.Parse("bad.toml", text, errors), Is.Null);
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.Contain(reason));
        }

        [Test]
        public void AHostileGivenNameCannotCarryControlCharacters()
        {
            var c = new CultureNameCatalog();
            var errors = new List<string>();
            c.Add(CultureNameStyle.Parse("evil", "culture = \"evil\"\nperson_order = [\"{given} {family}\"]\n[patterns]\nperson = [\"{given}\"]\n[parts]\ngiven = [\"Bad\\u202eName\\u0007\"]\nfamily = [\"" + new string('x', 300) + "\"]\n", errors));
            Assert.That(errors, Is.Empty);
            string name = ResidentNameBook.Person(c, "evil", 1, 1, 1, false, Head);
            Assert.That(name.Length, Is.LessThanOrEqualTo(CityNameCatalog.MaxChars));
            Assert.That(name.Any(ch => char.IsControl(ch) || ch == '‮'), Is.False);
        }
    }
}
