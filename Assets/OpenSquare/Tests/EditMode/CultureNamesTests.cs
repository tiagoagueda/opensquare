using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Naming;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Names per culture (issue #774, docs/MODDING.md "Names per culture"): the shipped
    /// cultures' files, the generator's determinism and fallbacks, and files that are not
    /// sound. Pure: runs in .NET too.
    /// </summary>
    public class CultureNamesTests
    {
        static readonly string[] Files =
        {
            "core.names/names/neutral.toml",
            "core.names/names/portugal.toml",
            "core.names/names/united-states.toml",
            "core.names/names/japan.toml",
            "core.region-north-america/names/canada.toml",
        };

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
            foreach (string file in Files) catalog.Add(CultureNameStyle.Parse(file, File.ReadAllText(Path.Combine(Packages(), file)), errors));
            Assert.That(errors, Is.Empty);
            Assert.That(catalog.Count, Is.EqualTo(Files.Length));
            return catalog;
        }

        [TestCase("")]
        [TestCase("pt")]
        [TestCase("us")]
        [TestCase("ja")]
        [TestCase("canada")]
        public void EveryCultureNamesEveryKindTheSameOnEveryMachine(string culture)
        {
            CultureNameCatalog a = Shipped(), b = Shipped();
            foreach (string kind in CultureNameCatalog.Kinds)
            {
                var seen = new HashSet<string>();
                for (ulong key = 0; key < 300; key++)
                {
                    string name = a.Generate(culture, kind, 7, key);
                    Assert.That(name, Is.Not.Empty, $"{culture} {kind} {key}");
                    Assert.That(b.Generate(culture, kind, 7, key), Is.EqualTo(name));
                    Assert.That(name.Length, Is.LessThanOrEqualTo(CityNameCatalog.MaxChars));
                    Assert.That(name, Does.Not.Contain("{"));
                    Assert.That(CityNameCatalog.Clean(name), Is.EqualTo(name));
                    seen.Add(name);
                }

                Assert.That(seen.Count, Is.GreaterThan(100), $"{culture} {kind} should not repeat itself");
            }
        }

        [Test]
        public void ACultureGivesNamesInItsOwnStyle()
        {
            CultureNameCatalog catalog = Shipped();
            // Japanese people are named family name first, from the family list.
            var japaneseFamilies = new HashSet<string> { "Sato", "Suzuki", "Takahashi", "Tanaka", "Watanabe", "Ito", "Yamamoto", "Nakamura",
                "Kobayashi", "Kato", "Yoshida", "Yamada", "Sasaki", "Yamaguchi", "Matsumoto", "Inoue", "Kimura", "Hayashi", "Shimizu",
                "Saito", "Mori", "Ikeda", "Hashimoto", "Ishikawa" };
            for (ulong key = 0; key < 100; key++)
            {
                string person = catalog.Generate("ja", CultureNameCatalog.Person, 1, key);
                Assert.That(japaneseFamilies, Has.Member(person.Split(' ')[0]), person);
            }

            // Portuguese districts are bairros, quintas and the like, never an American one.
            for (ulong key = 0; key < 100; key++)
            {
                string district = catalog.Generate("pt", CultureNameCatalog.District, 1, key);
                Assert.That(district, Does.StartWith("Bairro").Or.StartWith("Quinta").Or.StartWith("Alto").Or.StartWith("Casal").Or.StartWith("Urbaniza"), district);
            }
        }

        [Test]
        public void AnUnknownCultureFallsBackOnItsLanguageThenTheNeutralOne()
        {
            CultureNameCatalog catalog = Shipped();
            Assert.That(catalog.StyleFor("pt-br").Culture, Is.EqualTo("pt"), "the language before the dash");
            Assert.That(catalog.StyleFor("PT").Culture, Is.EqualTo("pt"), "any case");
            Assert.That(catalog.StyleFor("xx").Culture, Is.EqualTo(string.Empty), "the neutral culture");
            Assert.That(catalog.StyleFor(null).Culture, Is.EqualTo(string.Empty));
            Assert.That(catalog.Generate("xx", CultureNameCatalog.Firm, 3, 9), Is.EqualTo(catalog.Generate("", CultureNameCatalog.Firm, 3, 9)));
        }

        [Test]
        public void AKindACultureLeavesOutTakesTheNeutralOnes()
        {
            var catalog = Shipped();
            var errors = new List<string>();
            catalog.Add(CultureNameStyle.Parse("test", "culture = \"zz\"\n[patterns]\nperson = [\"{a}\"]\n[parts]\na = [\"Zed\"]\n", errors));
            Assert.That(errors, Is.Empty);
            Assert.That(catalog.Generate("zz", CultureNameCatalog.Person, 1, 1), Is.EqualTo("Zed"));
            Assert.That(catalog.Generate("zz", CultureNameCatalog.District, 1, 1), Is.EqualTo(catalog.Generate("", CultureNameCatalog.District, 1, 1)));
        }

        [Test]
        public void NamesInUseAreNotGivenWhileThereAreOthers()
        {
            CultureNameCatalog catalog = Shipped();
            var inUse = new HashSet<string>();
            for (ulong key = 0; key < 200; key++)
            {
                string name = catalog.Generate("us", CultureNameCatalog.District, 5, key, inUse);
                Assert.That(inUse.Add(name), Is.True, $"{name} was given twice");
            }
        }

        [Test]
        public void AKindOfNameHasItsOwnOrder()
        {
            CultureNameCatalog catalog = Shipped();
            string firm = catalog.Generate("us", CultureNameCatalog.Firm, 5, 12);
            string district = catalog.Generate("us", CultureNameCatalog.District, 5, 12);
            Assert.That(firm, Is.Not.EqualTo(district));
        }

        [TestCase("culture = \"x\"\n", "patterns")]
        [TestCase("culture = 4\n[patterns]\nperson = [\"{a}\"]\n[parts]\na = [\"A\"]\n", "culture")]
        [TestCase("[patterns]\nanimal = [\"{a}\"]\n[parts]\na = [\"A\"]\n", "animal")]
        [TestCase("[patterns]\nperson = [\"{b}\"]\n[parts]\na = [\"A\"]\n", "part 'b'")]
        [TestCase("[patterns]\nperson = []\n[parts]\na = [\"A\"]\n", "person")]
        [TestCase("[patterns]\n[parts]\na = [\"A\"]\n", "at least one")]
        [TestCase("[patterns]\nperson = [\"{a\"]\n[parts]\na = [\"A\"]\n", "unclosed")]
        [TestCase("not toml at all", "")]
        public void AFileThatIsNotSoundIsRefusedWithItsReason(string text, string reason)
        {
            var errors = new List<string>();
            Assert.That(CultureNameStyle.Parse("bad.toml", text, errors), Is.Null);
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.StartWith("bad.toml: "));
            Assert.That(errors[0], Does.Contain(reason));
        }

        [Test]
        public void AHostileFileCannotMakeNamesWithControlCharactersOrLengths()
        {
            var catalog = new CultureNameCatalog();
            var errors = new List<string>();
            string text = "culture = \"evil\"\n[patterns]\nperson = [\"{a}\"]\n[parts]\na = [\"Bad\\u202eName\\u0007\", \"" + new string('x', 300) + "\"]\n";
            catalog.Add(CultureNameStyle.Parse("evil", text, errors));
            Assert.That(errors, Is.Empty);
            for (ulong key = 0; key < 20; key++)
            {
                string name = catalog.Generate("evil", CultureNameCatalog.Person, 1, key);
                Assert.That(name.Length, Is.LessThanOrEqualTo(CityNameCatalog.MaxChars));
                Assert.That(name.Any(c => char.IsControl(c) || c == '‮'), Is.False, "control and direction characters are dropped");
            }
        }

        [Test]
        public void NoCulturesGiveNothingAndNoError()
        {
            Assert.That(new CultureNameCatalog().Generate("pt", CultureNameCatalog.Person, 1, 1), Is.Empty);
        }
    }
}
