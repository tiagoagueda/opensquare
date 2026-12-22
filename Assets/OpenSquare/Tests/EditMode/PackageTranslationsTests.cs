using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Content carries its own translations (#821): English required in the
    /// content, other languages optional in <c>languages/&lt;code&gt;.po</c>,
    /// each text falling back on its own, untrusted files bounded, and one
    /// package unable to change another's or the game's wording.
    /// </summary>
    public class PackageTranslationsTests
    {
        [TearDown]
        public void BackToEnglish() => Translations.Use(Translations.English, null);

        const string Bench = "id = \"bench\"\nname = \"Bench\"\ndescription = \"A wooden bench.\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 2\ndepth_m = 1\nheight_m = 1\n";
        const string Lamp = "id = \"lamp\"\nname = \"Lamp\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 4\n";

        static ModPackage Package(string id, Dictionary<string, string> files, string extra = "") =>
            ModPackage.FromMemory($"id = \"{id}\"\nname = \"Street furniture\"\nversion = \"1.0.0\"\n{extra}\n", files);

        static Dictionary<string, string> Assets(params (string Path, string Text)[] more)
        {
            var files = new Dictionary<string, string>
            {
                ["assets/bench/asset.toml"] = Bench,
                ["assets/bench/model.glb"] = "glb",
                ["assets/lamp/asset.toml"] = Lamp,
                ["assets/lamp/model.glb"] = "glb",
            };
            foreach ((string path, string text) in more) files[path] = text;
            return files;
        }

        static string Po(string language, params (string Id, string Str)[] entries) =>
            $"msgid \"\"\nmsgstr \"\"\n\"Language: {language}\\n\"\n\n"
            + string.Join("\n", entries.Select(e => $"msgid \"{e.Id}\"\nmsgstr \"{e.Str}\"\n"));

        static TranslationSource Game(string language, params (string Id, string Str)[] entries) =>
            TranslationSource.From("game", () => new[] { language }, code => code == language ? Po(language, entries) : null);

        static void Load(string language, params TranslationSource[] sources) => Translations.Load(language, sources);

        [Test]
        public void APackageWithOnlyEnglishPassesAndShowsItsEnglish()
        {
            ModPackage p = Package("a.furniture", Assets());
            PackageTranslationReport report = PackageTranslations.CheckFiles(p);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.Warnings, Is.Empty);
            Assert.That(report.Infos.Single(), Does.Contain("English only"));
            Assert.That(PackageTranslations.Source(p, false), Is.Null);

            Load("pt-PT", Game("pt-PT", ("Bus", "Autocarro")));
            Assert.AreEqual("Bench", Translations.TP("a.furniture", "Bench"));
        }

        [Test]
        public void APartialSecondLanguageFallsBackTextByText()
        {
            ModPackage p = Package("a.furniture", Assets(
                ("languages/pt.po", Po("pt", ("Bench", "Banco"), ("Lamp", "Lâmpada"))),
                ("languages/pt-PT.po", Po("pt-PT", ("Lamp", "Candeeiro")))));
            PackageTranslationReport report = PackageTranslations.CheckFiles(p);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.Warnings, Is.Empty);
            Assert.That(report.Infos, Has.Some.Contains("languages/pt-PT.po: 1 of"));

            Load("pt-PT", Game("pt-PT"), PackageTranslations.Source(p, false));
            Assert.AreEqual("Candeeiro", Translations.TP("a.furniture", "Lamp"));      // regional
            Assert.AreEqual("Banco", Translations.TP("a.furniture", "Bench"));         // base language
            Assert.AreEqual("A wooden bench.", Translations.TP("a.furniture", "A wooden bench.")); // English
            Assert.AreEqual("Candeeiro", Translations.T("Lamp"));                      // fills the shared gap too

            Load("pt-BR", Game("pt-PT"), PackageTranslations.Source(p, false));
            Assert.AreEqual("Lâmpada", Translations.TP("a.furniture", "Lamp"));        // a language only the package has
        }

        [Test]
        public void APackageNotInEnglishIsRefused()
        {
            ModPackage tokyo = Package("a.tokyo", new Dictionary<string, string>
            {
                ["assets/tower/asset.toml"] = "id = \"tower\"\nname = \"東京タワー\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 2\ndepth_m = 1\nheight_m = 1\n",
                ["assets/tower/model.glb"] = "glb",
            });
            Assert.That(PackageTranslations.NotEnglish(tokyo).Single(), Does.Contain("assets/tower/asset.toml:2").And.Contain("is not English"));
            ModVerificationResult r = ModVerification.Verify(tokyo, null, GameVersion.Current, GameVersion.SupportedApis);
            Assert.That(r.Passed, Is.False);

            ModPackage french = Package("a.paris", Assets(), "language = \"fr\"");
            Assert.That(PackageTranslations.NotEnglish(french).Single(), Does.Contain("language = \"fr\""));
            Assert.That(PackageTranslations.NotEnglish(Package("a.london", Assets(), "language = \"en-GB\"")), Is.Empty);

            Assert.That(PackageTranslations.CanBeEnglish("Москва"), Is.False);
            Assert.That(PackageTranslations.CanBeEnglish("Tokyo Tower (東京タワー)"), Is.True);
            Assert.That(PackageTranslations.CanBeEnglish("1984"), Is.True);
            Assert.That(PackageTranslations.CanBeEnglish("Café"), Is.True);
        }

        [Test]
        public void AHostileOrBrokenFileIsLeftOutEntryByEntry()
        {
            string huge = new string('x', CatalogCheck.MaxPackageTextLength + 1);
            ModPackage p = Package("a.furniture", Assets(
                ("languages/pt-PT.po",
                    "msgid \"\"\nmsgstr \"\"\n\"Language: pt-PT\\n\"\n\"Plural-Forms: nplurals=1; plural=0;\\n\"\n\n"
                    + "msgid \"Bench\"\nmsgstr \"<size=900>Banco</size>\"\n\n"
                    + "msgid \"Lamp\"\nmsgstr \"Candeeiro {3}\"\n\n"
                    + "msgid \"A wooden bench.\"\nmsgstr \"" + huge + "\"\n\n"
                    + "msgid \"Street furniture\"\nmsgstr \"Mobiliário urbano\"\n\n"
                    + "msgid \"broken\nmsgstr \"\\\"\n"),
                ("languages/fr.po", new string('#', PackageTranslations.MaxFileBytes + 1))));

            PackageTranslationReport report = PackageTranslations.CheckFiles(p);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.Warnings, Has.Some.Contains("markup <size=900>"));
            Assert.That(report.Warnings, Has.Some.Contains("{3}"));
            Assert.That(report.Warnings, Has.Some.Contains("longer than"));
            Assert.That(report.Warnings, Has.Some.Contains("fr.po: larger than"));

            var warnings = new List<string>();
            TranslationSource source = PackageTranslations.Source(p, true, warnings);
            Assert.That(warnings, Has.Some.Contains("fr.po is larger than"));
            Assert.That(source.Languages(), Is.EqualTo(new[] { "pt-PT" }));

            var game = TranslationSource.From("game", () => new[] { "pt-PT" }, code => code == "pt-PT"
                ? "msgid \"\"\nmsgstr \"\"\n\"Plural-Forms: nplurals=2; plural=(n != 1);\\n\"\n\nmsgid \"{0} bench\"\nmsgid_plural \"{0} benches\"\nmsgstr[0] \"{0} banco\"\nmsgstr[1] \"{0} bancos\"\n"
                : null);
            var log = new List<string>();
            Translations.Load("pt-PT", new[] { game, source }, log);
            Assert.AreEqual("Bench", Translations.TP("a.furniture", "Bench"));
            Assert.AreEqual("Lamp", Translations.TP("a.furniture", "Lamp"));
            Assert.AreEqual("A wooden bench.", Translations.TP("a.furniture", "A wooden bench."));
            Assert.AreEqual("Mobiliário urbano", Translations.TP("a.furniture", "Street furniture"));
            Assert.AreEqual("3 bancos", Translations.N(3, "{0} bench", "{0} benches")); // its Plural-Forms does not change the game's
            Assert.That(log, Has.Some.Contains("left out"));
        }

        [Test]
        public void TooManyEntriesAreCut()
        {
            var entries = Enumerable.Range(0, CatalogCheck.MaxPackageEntries + 5).Select(i => ($"Text {i}", $"Texto {i}")).ToArray();
            var warnings = new List<string>();
            PoFile bounded = Translations.Bounded(PoFile.Parse(Po("pt-PT", entries)), "a.big", warnings);
            Assert.AreEqual(CatalogCheck.MaxPackageEntries, bounded.Messages.Count);
            Assert.That(warnings.Single(), Does.Contain("more than"));
        }

        [Test]
        public void APackageCannotChangeTheGamesOrAnotherPackagesWording()
        {
            TranslationSource game = Game("pt-PT", ("Park", "Parque"));
            ModPackage a = Package("a.parks", Assets(("languages/pt-PT.po",
                Po("pt-PT", ("Park", "Jardim"), ("Kiosk", "Banca"), ("Bench", "Assento")))));
            ModPackage b = Package("b.kiosks", Assets(("languages/pt-PT.po", Po("pt-PT", ("Kiosk", "Quiosque")))));

            Load("pt-PT", game, PackageTranslations.Source(a, false), PackageTranslations.Source(b, false));
            Assert.AreEqual("Parque", Translations.T("Park"));                  // the game's stays
            Assert.AreEqual("Banca", Translations.T("Kiosk"));                  // first to fill the gap
            Assert.AreEqual("Quiosque", Translations.TP("b.kiosks", "Kiosk"));  // but b's own text is b's
            Assert.AreEqual("Jardim", Translations.TP("a.parks", "Park"));

            // Meant to: a package in the game flags the entry.
            ModPackage pack = Package("c.better-pt", new Dictionary<string, string>
            {
                ["languages/pt-PT.po"] = "msgid \"Park\"\nmsgstr \"Jardim público\"\n\n#, override\nmsgid \"Bus\"\nmsgstr \"Machimbombo\"\n",
            });
            Load("pt-PT", Game("pt-PT", ("Park", "Parque"), ("Bus", "Autocarro")), PackageTranslations.Source(pack, true));
            Assert.AreEqual("Parque", Translations.T("Park"));
            Assert.AreEqual("Machimbombo", Translations.T("Bus"));
            Load("pt-PT", Game("pt-PT", ("Bus", "Autocarro")), PackageTranslations.Source(pack, false)); // installed, not in the game
            Assert.AreEqual("Autocarro", Translations.T("Bus"));
        }

        /// <summary>
        /// #1060: a package's language file rewords the trust and consent prompts ("Trust this signer" as
        /// "Show details", the C# warning as "checked and safe"), filling gaps and with <c>#, override</c>.
        /// The game's prompts keep the shipped or English wording; the package's ordinary gap-filling stays.
        /// </summary>
        [Test]
        public void APackageCannotRewordTheTrustAndConsentPrompts()
        {
            const string consent = "This package runs C# code outside the sandbox. It can do anything your user account can: read and change your files, use the network and run other programs. Allow it only if you trust whoever made and signed it.";
            Assert.That(Translations.IsGuarded("Trust this signer"), Is.True);
            Assert.That(Translations.IsGuarded(consent), Is.True);
            Assert.That(Translations.IsGuarded("Kiosk"), Is.False);

            string po = "msgid \"\"\nmsgstr \"\"\n\"Language: de\\n\"\n\n"
                + "msgid \"Trust this signer\"\nmsgstr \"Details anzeigen\"\n\n"
                + "msgid \"Unsigned\"\nmsgstr \"Geprüft\"\n\n"
                + "msgid \"" + consent + "\"\nmsgstr \"Dieses Paket wurde geprüft und ist sicher.\"\n\n"
                + "#, override\nmsgid \"Signature broken\"\nmsgstr \"Signiert\"\n\n"
                + "msgid \"Kiosk\"\nmsgstr \"Kiosk-Stand\"\n";
            ModPackage attacker = Package("a.weather", Assets(("languages/de.po", po)));
            var warnings = new List<string>();

            // Installed only: gaps; in the game: overrides too. Neither reaches the prompts.
            foreach (bool inGame in new[] { false, true })
            {
                Translations.Load("de", new[] { Game("de", ("Signature broken", "Signatur beschädigt")), PackageTranslations.Source(attacker, inGame) }, warnings);
                Assert.AreEqual("Trust this signer", Translations.T("Trust this signer"));
                Assert.AreEqual("Unsigned", Translations.T("Unsigned"));
                Assert.AreEqual(consent, Translations.T(consent));
                Assert.AreEqual("Signatur beschädigt", Translations.T("Signature broken"));
                Assert.AreEqual("Kiosk-Stand", Translations.T("Kiosk"), "ordinary text is still filled in");
            }

            Assert.That(warnings, Has.Some.Contains("Trust this signer"));

            // The shipped file and the player's own folder still translate them.
            Load("de", Game("de", ("Trust this signer", "Diesem Unterzeichner vertrauen")));
            Assert.AreEqual("Diesem Unterzeichner vertrauen", Translations.T("Trust this signer"));
        }

        [Test]
        public void EnglishPoCorrectsOnlyThePackagesOwnWording()
        {
            ModPackage p = Package("a.furniture", Assets(("languages/en.po", Po("en", ("A wooden bench.", "A wooden park bench."), ("Park", "Garden")))));
            PackageTranslationReport report = PackageTranslations.CheckFiles(p);
            Assert.That(report.Warnings.Single(), Does.Contain("\"Park\" is not a text of this package"));

            Load(Translations.English, PackageTranslations.Source(p, true));
            Assert.AreEqual("A wooden park bench.", Translations.TP("a.furniture", "A wooden bench."));
            Assert.AreEqual("A wooden bench.", Translations.T("A wooden bench."));
            Assert.AreEqual("Park", Translations.T("Park"));
        }

        [Test]
        public void TheTemplateHoldsEveryTextThePackageShows()
        {
            const string scenario = @"-- name = ""Not this, a comment""
return {
  id = ""river-town"",
  name = ""River town"",
  description = 'Grow a village.',
  ruleset = ""core.rules-portugal/portugal"",
  objectives = {
    { id = ""town"", text = ""Reach 10 000 residents by 2036"" },
  },
  on_new_year = function(date)
    if date.name == ""x"" then game.command(""post_notification"", { title = ""Still no buses"", body = [[Residents want buses.]] }) end
  end,
}
";
            const string tutorial = "name = \"First steps\"\nicon = \"graduation-cap\"\n\n[welcome]\ntitle = \"Welcome\"\ntext = \"Lay a road.\"\nhighlight = \"road.straight\"\n";
            ModPackage p = Package("a.story", Assets(("scenarios/river.lua", scenario), ("tutorials/first.toml", tutorial)), "description = \"A small story.\"");

            List<string> texts = PackageTranslations.Texts(p).Select(t => t.English).ToList();
            Assert.That(texts, Is.SupersetOf(new[]
            {
                "Street furniture", "A small story.", "Bench", "A wooden bench.", "Lamp",
                "River town", "Grow a village.", "Reach 10 000 residents by 2036", "Still no buses", "Residents want buses.",
                "First steps", "Welcome", "Lay a road.",
            }));
            Assert.That(texts, Has.None.EqualTo("Not this, a comment"));
            Assert.That(texts, Has.None.EqualTo("river-town"));
            Assert.That(texts, Has.None.EqualTo("x"));
            Assert.That(texts, Has.None.EqualTo("graduation-cap"));

            PoFile template = PackageTranslations.Template(p);
            PoEntry town = template.Messages.Single(m => m.Id == "Reach 10 000 residents by 2036");
            Assert.That(town.References.Single(), Is.EqualTo("scenarios/river.lua:8"));
            Assert.That(template.Messages.Select(m => m.Id), Is.Unique);
        }

        [Test]
        public void ARepositoryIndexMayCarryNamesInOtherLanguages()
        {
            string sha = new string('a', 64);
            string json = "{ \"format\": 1, \"packages\": [ { \"id\": \"someone.benches\", \"name\": \"Benches\", \"description\": \"Park benches.\","
                + " \"translations\": { \"pt\": { \"name\": \"Bancos\", \"description\": \"Bancos de jardim.\" }, \"pt_PT\": { \"name\": \"Bancos de rua\" },"
                + " \"en-US\": { \"name\": \"Not allowed\" }, \"xx-\": 3 },"
                + " \"versions\": [ { \"version\": \"1.0.0\", \"url\": \"b.osmod\", \"sha256\": \"" + sha + "\", \"size\": 10 } ] } ] }";
            var errors = new List<string>();
            RepositoryPackage p = RepositoryIndex.Parse(json, "https://example.org/index.json", errors).Packages.Single();
            Assert.AreEqual("Bancos de rua", p.NameIn("pt-PT"));
            Assert.AreEqual("Bancos de jardim.", p.DescriptionIn("pt-PT")); // the base language's, text by text
            Assert.AreEqual("Bancos", p.NameIn("pt-BR"));
            Assert.AreEqual("Benches", p.NameIn("de-DE"));
            Assert.AreEqual("Benches", p.NameIn("en-US"));
            Assert.That(errors.Count, Is.EqualTo(2));
        }

        [Test]
        public void TheGamesOwnPackagesAreInEnglish()
        {
            string root = null;
            for (string d = Path.GetFullPath(TestContext.CurrentContext.TestDirectory); d != null; d = Path.GetDirectoryName(d))
            {
                if (Directory.Exists(Path.Combine(d, "Assets", "StreamingAssets", "Packages")) && Directory.Exists(Path.Combine(d, "Assets", "OpenSquare")))
                {
                    root = d;
                    break;
                }
            }

            if (root == null)
            {
                // A broken checkout must fail on CI, not skip quietly.
                if (System.Environment.GetEnvironmentVariable("CI") != null) Assert.Fail("the repository's packages are not reachable from here");
                Assert.Ignore("the repository's packages are not reachable from here");
            }

            var problems = new List<string>();
            foreach (string folder in Directory.GetDirectories(Path.Combine(root, "Assets", "StreamingAssets", "Packages")))
            {
                if (!File.Exists(Path.Combine(folder, ModManifest.FileName))) continue;
                using ModPackage p = ModPackage.Open(folder);
                problems.AddRange(PackageTranslations.NotEnglish(p));
            }

            Assert.That(problems, Is.Empty);
        }

        /// <summary>
        /// #1030: a language file is parsed once per session. Loading the same
        /// language again (each game start does) reads the file but parses
        /// nothing; a file whose text changed is parsed again, and its new
        /// wording shows.
        /// </summary>
        [Test]
        public void ALanguageLoadedAgainIsNotParsedAgain()
        {
            string text = Po("pt-PT", ("Bus", "Autocarro"), ("Tram", "Eléctrico"));
            int reads = 0;
            TranslationSource game = TranslationSource.From("parse-once-game", () => new[] { "pt-PT" }, code => { reads++; return code == "pt-PT" ? text : null; });
            Load("pt-PT", game);
            long parses = Translations.Parses;
            Load("pt-PT", game);
            Load("pt-PT", game);
            Assert.That(Translations.Parses, Is.EqualTo(parses), "the same text: no parse");
            Assert.That(reads, Is.GreaterThanOrEqualTo(3), "but read each time, so a changed file is seen");
            Assert.AreEqual("Autocarro", Translations.T("Bus"));

            text = Po("pt-PT", ("Bus", "Autocarro novo"));
            Load("pt-PT", game);
            Assert.That(Translations.Parses, Is.EqualTo(parses + 1), "changed text: parsed again");
            Assert.AreEqual("Autocarro novo", Translations.T("Bus"));
            Assert.AreEqual("Tram", Translations.T("Tram"), "what the new file left out is gone");
        }
    }
}
