using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Localization;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A language can be chosen once half its texts are translated (#1509):
    /// below that it is listed greyed with its share, unless it is the one in use.
    /// </summary>
    public class LanguageShareTests
    {
        const string Header = "msgid \"\"\nmsgstr \"\"\n\"Language: {0}\\n\"\n\n";

        static string Po(string language, params string[] entries) =>
            string.Format(Header, language) + string.Join("\n", entries);

        static string Entry(string id, string str, bool fuzzy = false) =>
            (fuzzy ? "#, fuzzy\n" : string.Empty) + $"msgid \"{id}\"\nmsgstr \"{str}\"\n";

        static string Plural(string id, params string[] forms) =>
            $"msgid \"{id}\"\nmsgid_plural \"{id}s\"\n" + string.Concat(forms.Select((f, i) => $"msgstr[{i}] \"{f}\"\n"));

        static string Template(params string[] ids) =>
            "msgid \"\"\nmsgstr \"\"\n\"Project-Id-Version: OpenSquare\\n\"\n\n"
            + string.Join("\n", ids.Select(id => id.EndsWith("household")
                ? $"msgid \"{id}\"\nmsgid_plural \"{id}s\"\nmsgstr[0] \"\"\nmsgstr[1] \"\"\n"
                : $"msgid \"{id}\"\nmsgstr \"\"\n"));

        static TranslationSource Files(params (string Code, string Text)[] files) =>
            TranslationSource.From("game", () => files.Select(f => f.Code), code => files.FirstOrDefault(f => f.Code == code).Text);

        string m_Folder;

        [SetUp]
        public void MakeFolder()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "os-share-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void RemoveFolder()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        [Test]
        public void AFileWithNothingTranslatedIsListedButNotAvailable()
        {
            var source = Files(("de", Po("de", Entry("Bus", ""), Entry("Train", ""))));
            Dictionary<string, double> shares = Translations.Shares(new[] { source });
            Assert.That(shares["de"], Is.EqualTo(0));
            Assert.That(Translations.Available(new[] { source }), Is.EqualTo(new[] { Translations.English }));

            var empty = Files(("fi", Po("fi")));
            Assert.That(Translations.Shares(new[] { empty })["fi"], Is.EqualTo(0), "a file with only its header");
            Assert.That(Translations.Available(new[] { empty }), Does.Not.Contain("fi"));
        }

        [Test]
        public void HalfTranslatedIsAvailableAndLessIsNot()
        {
            var source = Files(
                ("de", Po("de", Entry("Bus", "Bus"), Entry("Train", ""))),
                ("fr", Po("fr", Entry("Bus", "Bus"), Entry("Train", "Train"), Entry("Mods", ""))),
                ("it", Po("it", Entry("Bus", "Autobus"), Entry("Train", ""), Entry("Mods", ""))));
            Dictionary<string, double> shares = Translations.Shares(new[] { source });
            Assert.That(shares["de"], Is.EqualTo(0.5));
            Assert.That(shares["it"], Is.EqualTo(1 / 3.0).Within(1e-9));
            Assert.That(Translations.MinimumShare, Is.EqualTo(0.5));
            Assert.That(Translations.Available(new[] { source }), Is.EqualTo(new[] { "de", Translations.English, "fr" }), "exactly half, and more, can be chosen");
        }

        [Test]
        public void FuzzyEntriesAndPluralsWithAnEmptyFormDoNotCount()
        {
            var source = Files(("pl", Po("pl",
                Entry("Bus", "Autobus"),
                Entry("Train", "Pociąg", fuzzy: true),
                Plural("{0} household", "{0} gospodarstwo", "", "{0} gospodarstw"),
                Plural("{0} car", "{0} samochód", "{0} samochody", "{0} samochodów"))));
            Assert.That(Translations.Shares(new[] { source })["pl"], Is.EqualTo(0.5), "Bus and the full plural: 2 of 4");
        }

        [Test]
        public void TheTemplateCountsAndTheFilesOwnEntriesOnlyWithoutOne()
        {
            // A file updated long ago has fewer entries than the game now has: the template counts.
            File.WriteAllText(Path.Combine(m_Folder, TranslationSource.TemplateFile), Template("Bus", "Train", "Mods", "{0} household"));
            File.WriteAllText(Path.Combine(m_Folder, "nl.po"), Po("nl", Entry("Bus", "Bus"), Entry("Gone", "Weg")));
            File.WriteAllText(Path.Combine(m_Folder, "sv.po"), Po("sv", Entry("Bus", "Buss"), Plural("{0} household", "{0} hushåll", "{0} hushåll")));
            var folder = TranslationSource.Folder(m_Folder);
            Dictionary<string, double> shares = Translations.Shares(new[] { folder });
            Assert.That(shares["nl"], Is.EqualTo(0.25), "1 of the template's 4; a text the game no longer has does not count");
            Assert.That(shares["sv"], Is.EqualTo(0.5));
            Assert.That(Translations.Available(m_Folder), Is.EqualTo(new[] { Translations.English, "sv" }));

            File.Delete(Path.Combine(m_Folder, TranslationSource.TemplateFile));
            Assert.That(Translations.Shares(new[] { folder })["nl"], Is.EqualTo(1), "no template: the file's own entries");
        }

        [Test]
        public void EachFileIsCountedOnceWhileItStaysTheSame()
        {
            string path = Path.Combine(m_Folder, "da.po");
            File.WriteAllText(path, Po("da", Entry("Bus", "Bus"), Entry("Train", "")));
            var folder = TranslationSource.Folder(m_Folder);
            Translations.Shares(new[] { folder });
            long counts = Translations.Counts;
            Assert.That(Translations.Shares(new[] { folder })["da"], Is.EqualTo(0.5));
            Assert.That(Translations.NativeName("da", new[] { folder }), Is.EqualTo("da"));
            Assert.That(Translations.Counts, Is.EqualTo(counts), "unchanged: not read or counted again");

            File.WriteAllText(path, Po("da", Entry("Bus", "Bus"), Entry("Train", "Tog")));
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));
            Assert.That(Translations.Shares(new[] { folder })["da"], Is.EqualTo(1));
            Assert.That(Translations.Counts, Is.EqualTo(counts + 1), "changed: counted again");
        }

        [Test]
        public void EnglishAndTheTestLanguageAreAlwaysAvailable()
        {
            Assert.That(Translations.Available(new TranslationSource[0]), Is.EqualTo(new[] { Translations.English }));
            var source = Files(("de", Po("de", Entry("Bus", ""))));
            List<string> available = Translations.Available(new[] { source }, includePseudo: true);
            Assert.That(available, Does.Contain(Translations.English));
            Assert.That(available, Does.Contain(Translations.Pseudo));
            Assert.That(available, Does.Not.Contain("de"));
        }

        [Test]
        public void TheLanguageInUseStaysAvailableBelowHalf()
        {
            var source = Files(("de", Po("de", Entry("Bus", "Bus"), Entry("Train", ""), Entry("Mods", ""))));
            Assert.That(Translations.Available(new[] { source }), Does.Not.Contain("de"));
            Assert.That(Translations.Available(new[] { source }, chosen: "de"), Does.Contain("de"));
            Assert.That(Translations.Available(new[] { source }, chosen: "es"), Does.Not.Contain("es"), "a language with no file is not made up");
        }

        [Test]
        public void ARegionalFileOverAFullBaseLanguageIsAvailable()
        {
            var source = Files(
                ("pt", Po("pt", Entry("Bus", "Autocarro"), Entry("Train", "Comboio"))),
                ("pt-BR", Po("pt-BR", Entry("Bus", "Ônibus"), Entry("Train", ""), Entry("Mods", ""))));
            Assert.That(Translations.Available(new[] { source }), Is.EqualTo(new[] { Translations.English, "pt", "pt-BR" }));
        }

        [Test]
        public void TheMenuGreysALittleTranslatedLanguageWithItsShare()
        {
            var shares = new Dictionary<string, double> { ["pt-PT"] = 0.9, ["de"] = 0.12, ["eo"] = 0.2 };
            List<string> available = Translations.AvailableFrom(shares, chosen: "eo");
            List<LanguageChoice> list = KnownLanguages.Choices(available, code => code, shares);
            Assert.That(list.Take(3).Select(c => c.Code), Is.EqualTo(new[] { "en-GB", "eo", "pt-PT" }));
            Assert.That(list.Take(3).All(c => c.Available), Is.True);
            Assert.That(list[2].Share, Is.EqualTo(0.9));
            Assert.That(list[0].Share, Is.LessThan(0), "English has no share");
            LanguageChoice de = list.Single(c => c.Code == "de");
            Assert.That(de.Available, Is.False, "listed, not choosable");
            Assert.That(de.Share, Is.EqualTo(0.12));
            Assert.That(de.Name, Is.EqualTo("Deutsch"), "a file without its own name takes the known one");
            Assert.That(list.Single(c => c.Code == "es").Share, Is.LessThan(0), "no file: no share");
            Assert.That(list.Count(c => c.Code == "de"), Is.EqualTo(1));
        }
    }
}
