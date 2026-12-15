using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Localization;

namespace OpenSquare.I18n.Tests
{
    /// <summary>Translator notes: which texts want one, the length flag, the baseline (issue #870).</summary>
    public class NoteLintTests
    {
        static PoFile TemplateOf(string code)
        {
            var scanner = new StringScanner(Path.GetTempPath());
            scanner.AddSource("Screen.cs", code);
            scanner.Scan();
            return Template.Build(scanner.Texts);
        }

        const string Source = @"
using OpenSquare.Core.Localization;
class Screen
{
    void Build(int n)
    {
        var a = Translations.T(""Grid"");
        // TRANSLATORS: the road grid overlay; a button
        var b = Translations.T(""Show grid"");
        var c = Translations.T(""Welcome to {0}"", city);
        var d = Translations.T(""Open the settings page and change it"");
        var e = Translations.TC(""verb"", ""Load"");
        // TRANSLATORS: max-length 6; column head of the budget table
        var f = Translations.T(""Income"");
        // TRANSLATORS: max-length 5; column head
        var g = Translations.T(""Expenses"");
    }
}";

        [Test]
        public void ShortTextsAndPlaceholderTextsWantANote()
        {
            PoFile pot = TemplateOf(Source);
            var missing = NoteLint.Missing(pot);
            CollectionAssert.AreEquivalent(new[] { "Grid", "Welcome to {0}" }, missing);
        }

        [Test]
        public void ANoteOrAContextIsEnough_AndLongTextsNeedNone()
        {
            PoFile pot = TemplateOf(Source);
            Assert.IsFalse(NoteLint.NeedsNote(pot.Messages.First(m => m.Id == "Show grid")));
            Assert.IsFalse(NoteLint.NeedsNote(pot.Messages.First(m => m.Id == "Load")));
            Assert.IsFalse(NoteLint.NeedsNote(pot.Messages.First(m => m.Id.StartsWith("Open the settings"))));
        }

        [Test]
        public void CountsWordsApartFromPlaceholders()
        {
            Assert.AreEqual(1, NoteLint.Words("{0} households"));
            Assert.AreEqual(3, NoteLint.Words("Open the {1:N0} map"), "the placeholder is not a word");
            Assert.AreEqual(0, NoteLint.Words("{0}%"));
        }

        [Test]
        public void ALengthNoteBecomesAFlag()
        {
            PoFile pot = TemplateOf(Source);
            PoEntry income = pot.Messages.First(m => m.Id == "Income");
            CollectionAssert.Contains(income.Flags, "max-length:6");
            CollectionAssert.DoesNotContain(pot.Messages.First(m => m.Id == "Grid").Flags, "max-length:6");

            // It survives writing, reading and a language update.
            PoFile back = PoFile.Parse(pot.Write());
            CollectionAssert.Contains(back.Messages.First(m => m.Id == "Income").Flags, "max-length:6");
            PoFile fr = Template.Update(pot, null, "fr-FR");
            CollectionAssert.Contains(fr.Messages.First(m => m.Id == "Income").Flags, "max-length:6");
        }

        [Test]
        public void TheSmallestLimitWinsAndNonsenseIsIgnored()
        {
            Assert.AreEqual(5, NoteLint.MaxLength(new[] { "max-length 9; a", "button, max-length 5" }));
            Assert.AreEqual(0, NoteLint.MaxLength(new[] { "max-length", "max-length x", "max-length 0" }));
        }

        [Test]
        public void EnglishLongerThanItsLimitIsReported()
        {
            PoFile pot = TemplateOf(Source);
            List<string> long_ = NoteLint.TooLong(pot);
            Assert.AreEqual(1, long_.Count, string.Join("\n", long_));
            StringAssert.Contains("Expenses", long_[0]);
        }

        [Test]
        public void ANewTextWithoutANoteFailsUnlessTheBaselineListsIt()
        {
            PoFile pot = TemplateOf(Source);
            var baseline = new HashSet<string> { "Grid" };
            List<string> problems = NoteLint.Problems(pot, baseline).Where(p => p.StartsWith("no translator note")).ToList();
            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("Welcome to {0}", problems[0]);

            baseline.Add("Welcome to {0}");
            Assert.IsFalse(NoteLint.Problems(pot, baseline).Any(p => p.StartsWith("no translator note")));
        }

        [Test]
        public void TheBaselineKeepsHardKeysIntact()
        {
            string path = Path.Combine(Path.GetTempPath(), "notes-baseline-" + System.Guid.NewGuid().ToString("N") + ".txt");
            string[] keys = { "#{0} hash first", "a\\b", "two\nlines", "verb\u0004Load", "  padded {0}  " };
            try
            {
                NoteLint.WriteBaseline(path, keys);
                CollectionAssert.AreEquivalent(keys, NoteLint.ReadBaseline(path));
                Assert.AreEqual(0, NoteLint.ReadBaseline(path + ".missing").Count);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>The repository itself: no text that wants a note has been added without one.</summary>
    public class NoteLintRepositoryTests
    {
        [Test]
        public void NoNewTextsWithoutANote()
        {
            string root = Program.FindRoot(Directory.GetCurrentDirectory());
            Assert.IsNotNull(root);
            List<string> problems = Program.NoteProblems(root);
            Assert.IsTrue(problems.Count == 0,
                "Write a // TRANSLATORS: note above each (docs/TRANSLATING.md). `dotnet run --project DotNet/OpenSquare.I18n -- lint-notes` lists them:\n" + string.Join("\n", problems));
        }
    }
}
